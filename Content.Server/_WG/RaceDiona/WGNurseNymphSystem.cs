using System.Linq;
using Content.Server.Body.Components;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Body.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// A nurse nymph clings to someone hurt and holds their bleeding wounds shut for ten minutes. It closes nothing: whatever
/// was not treated by then bleeds on when it lets go and walks home.
/// </summary>
public sealed partial class WGNurseNymphSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedBodySystem _parts = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCrowdSystem _crowd = default!;
    [Dependency] private WGDionaBodySystem _body = default!;
    [Dependency] private WoundBleedingSystem _bleeding = default!;
    [Dependency] private WoundSystem _wounds = default!;

    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(1);
    private TimeSpan _nextCheck;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCrowdComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGCrowdComponent, WGNurseNymphDoAfterEvent>(OnSent);
        SubscribeLocalEvent<WGNursedComponent, BeforeGibbedEvent>(OnBeforeGibbed);
        SubscribeLocalEvent<WGNursedComponent, ExaminedEvent>(OnExamined);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextCheck)
            return;

        _nextCheck = now + CheckEvery;
        // A patient put away in cryosleep gives the nymph back too.
        var query = AllEntityQuery<WGNursedComponent>();
        while (query.MoveNext(out var uid, out var nursed))
        {
            if (now >= nursed.Until || Paused(uid) || _mobState.IsDead(uid) || TerminatingOrDeleted(nursed.Nymph))
                LetGo((uid, nursed));
            else
                Hold((uid, nursed));
        }
    }

    private void OnGetVerbs(Entity<WGCrowdComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Target == ent.Owner || args.User != ent.Owner
            || ent.Comp.Extras.All(extra => extra.Post != WGNymphPost.Nurse) || !HasComp<WoundHostComponent>(args.Target))
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-diona-nurse-verb"),
            Message = Loc.GetString("wg-diona-nurse-verb-message"),
            Act = () => TrySend(ent, target),
        });
    }

    /// <summary>Starts setting a nurse on someone who bleeds, or tells the Diona why it can't.</summary>
    public bool TrySend(Entity<WGCrowdComponent> ent, EntityUid patient)
    {
        if (!_body.CanAct(ent) || !CanNurse(ent, patient))
            return false;

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.NurseDelay, new WGNurseNymphDoAfterEvent(), ent, target: patient)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        });
    }

    private bool CanNurse(EntityUid diona, EntityUid patient)
    {
        if (!_mobState.IsDead(patient) && !HasComp<WGNursedComponent>(patient) && Bleeds(patient).Any())
            return true;

        _popup.PopupEntity(Loc.GetString("wg-diona-nurse-refuse"), patient, diona);
        return false;
    }

    private IEnumerable<Entity<WoundBleedingComponent>> Bleeds(EntityUid body)
    {
        foreach (var (part, _) in _parts.GetBodyChildren(body))
        {
            if (!TryComp<WoundableComponent>(part, out var woundable))
                continue;

            foreach (var wound in _wounds.GetWounds((part, woundable)))
            {
                if (TryComp<WoundBleedingComponent>(wound, out var bleeding) && bleeding.CurrentRate > 0f)
                    yield return (wound, bleeding);
            }
        }
    }

    private void OnSent(Entity<WGCrowdComponent> ent, ref WGNurseNymphDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } patient)
            return;

        args.Handled = true;
        if (!_body.CanAct(ent) || !CanNurse(ent, patient) || !_crowd.TryTakeNurse(ent, out var nymph))
            return;

        var nursed = EnsureComp<WGNursedComponent>(patient);
        nursed.Nymph = nymph;
        nursed.Diona = ent;
        nursed.Until = _timing.CurTime + ent.Comp.NurseTime;
        nursed.Held.Clear();
        _containers.Insert(nymph, _containers.EnsureContainer<ContainerSlot>(patient, WGNursedComponent.Container));
        Hold((patient, nursed));
        _popup.PopupEntity(Loc.GetString("wg-diona-nurse-on", ("user", Identity.Entity(ent, EntityManager)),
            ("target", Identity.Entity(patient, EntityManager))), patient, PopupType.Medium);
    }

    /// <summary>Holds every wound that bleeds now, new ones included.</summary>
    private void Hold(Entity<WGNursedComponent> ent)
    {
        foreach (var wound in Bleeds(ent).ToList())
        {
            ent.Comp.Held.TryAdd(wound, wound.Comp.Treatment);
            _bleeding.SetTreatment(wound.Owner, BleedingTreatment.Clamped);
        }
    }

    /// <summary>The nymph climbs down and goes home, and what it held is dressed as it was before.</summary>
    private void LetGo(Entity<WGNursedComponent> ent)
    {
        foreach (var (wound, treatment) in ent.Comp.Held)
        {
            // Anything a medic did since stands.
            if (TryComp<WoundBleedingComponent>(wound, out var bleeding) && bleeding.Treatment == BleedingTreatment.Clamped)
                _bleeding.SetTreatment(wound, treatment);
        }

        var nymph = ent.Comp.Nymph;
        var paused = Paused(ent);
        var diona = ent.Comp.Diona;
        RemComp<WGNursedComponent>(ent);
        if (TerminatingOrDeleted(nymph))
            return;

        if (_containers.TryGetContainer(ent, WGNursedComponent.Container, out var container))
            _containers.Remove(nymph, container);

        // Someone put away for good leaves it no way home.
        if (paused && !TerminatingOrDeleted(diona))
            _transform.SetCoordinates(nymph, Transform(diona).Coordinates);

        _crowd.SendHome(nymph);
    }

    private void OnBeforeGibbed(Entity<WGNursedComponent> ent, ref BeforeGibbedEvent args)
    {
        LetGo(ent);
    }

    private void OnExamined(Entity<WGNursedComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-diona-nurse-examine", ("user", Identity.Entity(ent, EntityManager))));
    }
}
