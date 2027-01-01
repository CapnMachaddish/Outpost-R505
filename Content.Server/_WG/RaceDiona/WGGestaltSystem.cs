using Content.Server._Mono.Cloning;
using Content.Server._WG.Cloning;
using Content.Server._WG.Genitals;
using Content.Server.Administration.Logs;
using Content.Server.Body.Components;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Database;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Zombies;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// Reforming with the other nymphs of the same body close by brings a Diona back as itself. The body is grown as a clone's
/// is, so its account, company, traits and records come back the way a clone's do.
/// </summary>
public sealed partial class WGGestaltSystem : EntitySystem
{
    [Dependency] private GeneticCloningSystem _cloning = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGDionaBodySystem _body = default!;
    [Dependency] private WGSentNymphSystem _sent = default!;

    /// <summary>How many nymphs the head needs beside it.</summary>
    public const int Needed = 2;

    /// <summary>How far they may be from the head, in tiles.</summary>
    public const float Reach = 2f;

    /// <summary>How much further they may have been pushed by the time it is done.</summary>
    private const float Slack = 0.3f;

    /// <summary>A double click doesn't confirm anything, and a press long after the warning is a new one.</summary>
    private static readonly TimeSpan ConfirmDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ConfirmTime = TimeSpan.FromSeconds(15);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGGestaltComponent, BeforeGibbedEvent>(OnBeforeGibbed, before: [typeof(GenitalOrganSystem)]);
        SubscribeLocalEvent<WGGestaltNymphComponent, WGNymphSplitEvent>(OnSplit);
        SubscribeLocalEvent<WGGestaltNymphComponent, WGReformAttemptEvent>(OnReformAttempt);
        SubscribeLocalEvent<WGGestaltMemoryComponent, WGReformEvent>(OnReform);
        SubscribeLocalEvent<WGGestaltNymphComponent, WGReformEvent>(OnReformStranger);
    }

    #region Remembering

    private void OnBeforeGibbed(Entity<WGGestaltComponent> ent, ref BeforeGibbedEvent args)
    {
        if (IsWhole(ent))
            ent.Comp.Whole = _cloning.Snapshot(ent, EntityUid.Invalid);
    }

    /// <summary>Whether a body is still a person's own: a zombie has another look and another name.</summary>
    private bool IsWhole(EntityUid body)
    {
        return HasComp<HumanoidAppearanceComponent>(body) && !HasComp<ZombieComponent>(body);
    }

    private void OnSplit(Entity<WGGestaltNymphComponent> ent, ref WGNymphSplitEvent args)
    {
        // This one is out already.
        if (_sent.TakesPlaceOf(args.Body, ent))
            return;

        ent.Comp.Body = args.Body;
        if (!TryComp<WGGestaltComponent>(args.Body, out var gestalt))
            return;

        _body.Colour(ent, args.Body);

        // Only the head nymph is given the mind. A body nobody was in leaves nobody to come back.
        if (!IsWhole(args.Body)
            || !_mind.TryGetMind(ent, out var mindId, out _))
            return;

        // Without a snapshot the organ was cut out, and the body is still whole.
        var record = gestalt.Whole ?? _cloning.Snapshot(args.Body, mindId);
        record.Mind = mindId;
        EnsureComp<WGGestaltMemoryComponent>(ent).Record = record;
    }

    #endregion

    #region Reforming

    private void OnReformAttempt(Entity<WGGestaltNymphComponent> ent, ref WGReformAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (!TryComp<WGGestaltMemoryComponent>(ent, out var memory) || !IsOwnMind(ent, memory))
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-gather-stranger"), ent, ent);
            return;
        }

        memory.Gathering = false;
        var refusal = WhyNot(ent, memory.Record.Mind, Reach, out var others);
        if (refusal == null)
        {
            memory.Gathering = true;
            foreach (var other in others)
            {
                _stun.TryStun(other, args.Time, true);
            }

            _popup.PopupEntity(Loc.GetString("wg-diona-gather-start"), ent, ent, PopupType.Medium);
            return;
        }

        var now = _timing.CurTime;
        if (!CouldGather(ent) || now >= memory.ConfirmFrom && now < memory.ConfirmUntil)
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-gather-stranger"), ent, ent);
            return;
        }

        // There is no way back from being a stranger, so say what is missing first.
        args.Cancelled = true;
        if (now < memory.ConfirmUntil)
            return;

        memory.ConfirmFrom = now + ConfirmDelay;
        memory.ConfirmUntil = now + ConfirmTime;
        _popup.PopupEntity(Loc.GetString("wg-diona-gather-confirm", ("reason", Loc.GetString(refusal))), ent, ent, PopupType.LargeCaution);
    }

    private void OnReform(Entity<WGGestaltMemoryComponent> ent, ref WGReformEvent args)
    {
        if (!ent.Comp.Gathering)
            return;

        ent.Comp.Gathering = false;
        if (!TryComp<WGGestaltNymphComponent>(ent, out var nymph) || !IsOwnMind(ent, ent.Comp)
            || !_prototypes.TryIndex<SpeciesPrototype>(ent.Comp.Record.Species, out var species))
        {
            args.Cancelled = true;
            return;
        }

        if (WhyNot((ent, nymph), ent.Comp.Record.Mind, Reach + Slack, out var others) is { } refusal)
        {
            args.Cancelled = true;
            _popup.PopupEntity(Loc.GetString("wg-diona-gather-stopped", ("reason", Loc.GetString(refusal))), ent, ent, PopupType.LargeCaution);
            return;
        }

        var body = _cloning.Grow(ent.Comp.Record, species, _transform.GetMapCoordinates(ent));
        _cloning.AddJobComponents(body, ent.Comp.Record.Mind);
        EnsureComp<WGGrownBodyComponent>(body).Gathered = true;
        args.Body = body;
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(ent):player} gathered its nymphs and reformed as {ToPrettyString(body):entity}");

        // The reforming itself moves the mind over and takes the head away.
        DropGear(ent);
        foreach (var other in others)
        {
            DropGear(other);
            Del(other);
        }

        _popup.PopupEntity(Loc.GetString("wg-diona-gather-done", ("name", body)), body, PopupType.Medium);
    }

    /// <summary>A nymph that becomes a stranger goes too, and what hung on it stays. This may run before or after the other.</summary>
    private void OnReformStranger(Entity<WGGestaltNymphComponent> ent, ref WGReformEvent args)
    {
        if (!args.Cancelled && args.Body == null && CompOrNull<WGGestaltMemoryComponent>(ent)?.Gathering != true)
            DropGear(ent);
    }

    /// <summary>Whether whoever is in the head nymph is who the body belonged to, and not a ghost who took it over.</summary>
    private bool IsOwnMind(EntityUid head, WGGestaltMemoryComponent memory)
    {
        return _mind.TryGetMind(head, out var mindId, out _) && mindId == memory.Record.Mind;
    }

    /// <summary>
    /// Why the head can't come back as itself now, as the name of a string, or null if it can, with the nymphs it takes in.
    /// </summary>
    private string? WhyNot(Entity<WGGestaltNymphComponent> head, EntityUid mind, float reach, out List<EntityUid> others)
    {
        others = new List<EntityUid>();
        if (!TerminatingOrDeleted(head.Comp.Body))
            return "wg-diona-gather-refuse-body";

        // Growing in a pod, or left empty beside one.
        if (_cloning.HasLivingBody(mind))
            return "wg-diona-gather-refuse-clone";

        if (!IsLoose(head))
            return "wg-diona-gather-refuse-held";

        var played = false;
        foreach (var other in Siblings(head))
        {
            if (!IsLoose(other) || !_interaction.InRangeUnobstructed(head.Owner, other, reach))
                continue;

            // Whoever plays it keeps it. They can reform into a body of their own.
            if (IsPlayed(other))
                played = true;
            else if (others.Count < Needed)
                others.Add(other);
        }

        if (others.Count >= Needed)
            return null;

        return played ? "wg-diona-gather-refuse-played" : "wg-diona-gather-refuse-far";
    }

    /// <summary>Whether it is worth waiting: enough siblings live somewhere, or are still in the old body.</summary>
    private bool CouldGather(Entity<WGGestaltNymphComponent> head)
    {
        return !TerminatingOrDeleted(head.Comp.Body) || Siblings(head).Count >= Needed;
    }

    /// <summary>The other nymphs of the same body that are alive.</summary>
    private List<EntityUid> Siblings(Entity<WGGestaltNymphComponent> head)
    {
        var siblings = new List<EntityUid>();
        var query = EntityQueryEnumerator<WGGestaltNymphComponent>();
        while (query.MoveNext(out var uid, out var nymph))
        {
            if (uid != head.Owner && nymph.Body == head.Comp.Body && !TerminatingOrDeleted(uid) && !_mobState.IsDead(uid)
                && !HasComp<ZombieComponent>(uid))
                siblings.Add(uid);
        }

        return siblings;
    }

    private bool IsPlayed(EntityUid uid)
    {
        return HasComp<ActorComponent>(uid) || HasComp<VisitingMindComponent>(uid)
               || TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind;
    }

    /// <summary>Whether it is on the floor by itself: not carried, in a bag or in anything else.</summary>
    private bool IsLoose(EntityUid uid)
    {
        var xform = Transform(uid);
        return xform.ParentUid.IsValid() && (xform.ParentUid == xform.GridUid || xform.ParentUid == xform.MapUid);
    }

    private void DropGear(EntityUid nymph)
    {
        _body.DropGear(nymph);
        _sent.DropCarried(nymph);
    }

    #endregion
}
