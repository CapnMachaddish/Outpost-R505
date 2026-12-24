using System.Linq;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Administration.Logs;
using Content.Server.Forensics;
using Content.Server.Kitchen.EntitySystems;
using Content.Server.Nutrition.Components;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceFelionoid.Pride;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.ActionBlocker;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceFelionoid.Pride;

/// <summary>
/// Clawing open a fresh kill. An animal comes apart into the cuts a knife would get, only slower. A person's body gives a few
/// strips of flesh once and is left whole but for wounds that a medic can close: nothing is taken off or out of it, and it can
/// be revived or cloned as before. Only the dead can be clawed open, never someone who is out cold or in critical condition.
/// </summary>
public sealed partial class WGPrideClawSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ForensicsSystem _forensics = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharpSystem _sharp = default!;
    [Dependency] private WGPreySystem _prey = default!;
    [Dependency] private WGPrideMealSystem _meal = default!;
    [Dependency] private WolfmedShutdownSystem _shutdown = default!;
    [Dependency] private WolfmedWoundTraitSystem _traits = default!;
    [Dependency] private WoundSystem _wounds = default!;

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/cutlery.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGPrideHostComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGPrideHostComponent, WGClawOpenDoAfterEvent>(OnClawed);
    }

    private void OnMobState(MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
        {
            if (HasComp<ButcherableComponent>(args.Target))
                EnsureComp<WGDiedAtComponent>(args.Target).At = _timing.CurTime;
        }
        else
            RemComp<WGDiedAtComponent>(args.Target);
    }

    /// <summary>Offered on every dead body that can be butchered, so that it gives away nothing about whose it is.</summary>
    private void OnGetVerbs(Entity<WGPrideHostComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Target == args.User || !_mobState.IsDead(args.Target)
            || !IsPerson(args.Target) && !IsCarcass(args.Target, out _))
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryStart(ent, target),
            Text = Loc.GetString("wg-felionoid-claw-verb"),
            Message = Loc.GetString(IsPerson(target) ? "wg-felionoid-claw-verb-person" : "wg-felionoid-claw-verb-animal"),
            Icon = VerbIcon,
        });
    }

    /// <summary>Starts to claw a body open, or tells the Felionoid why not.</summary>
    public bool TryStart(Entity<WGPrideHostComponent> ent, EntityUid target)
    {
        if (!CanClaw(ent, target))
            return false;

        var delay = !IsPerson(target) && IsCarcass(target, out var butcher)
            ? TimeSpan.FromSeconds(butcher.ButcherDelay * ent.Comp.ClawDelayFactor)
            : ent.Comp.PersonDelay;

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, delay, new WGClawOpenDoAfterEvent(), ent, target)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
                DuplicateCondition = DuplicateConditions.SameEvent,
            }))
            return false;

        var name = Identity.Entity(target, EntityManager);
        _popup.PopupEntity(Loc.GetString("wg-felionoid-claw-start", ("target", name)), target, ent);
        _popup.PopupEntity(Loc.GetString("wg-felionoid-claw-start-others", ("cat", Identity.Entity(ent, EntityManager)), ("target", name)),
            target, Filter.PvsExcept(ent), true, IsPerson(target) ? PopupType.LargeCaution : PopupType.Small);
        _audio.PlayPvs(ent.Comp.ClawSound, target);
        if (IsPerson(target))
            _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent.Owner):player} started to claw open the body of {ToPrettyString(target):target}");

        return true;
    }

    private void OnClawed(Entity<WGPrideHostComponent> ent, ref WGClawOpenDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target)
            return;

        args.Handled = true;
        TryOpen(ent, target);
    }

    /// <summary>What finished clawing does. Everything is checked again, as a body can be revived or butchered meanwhile.</summary>
    public WGFeast? TryOpen(Entity<WGPrideHostComponent> ent, EntityUid target)
    {
        if (!CanClaw(ent, target))
            return null;

        _audio.PlayPvs(ent.Comp.ClawSound, Transform(target).Coordinates);
        if (IsPerson(target))
            return _meal.StartFeast(ent, OpenPerson(ent, target));

        if (!IsCarcass(target, out var butcher))
            return null;

        // The hunting system grades the cuts by how clean the kill was, as it does for a knife.
        var cuts = _sharp.Butcher(ent, target, ent, butcher, bareClaws: true);
        return _meal.StartFeast(ent, cuts.Where(cut => HasComp<FoodComponent>(cut)));
    }

    private bool CanClaw(Entity<WGPrideHostComponent> ent, EntityUid target)
    {
        if (TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target) || !_blocker.CanInteract(ent, target))
            return false;

        if (WhyNot(ent, target) is not { } refusal)
            return true;

        _popup.PopupEntity(Loc.GetString(refusal, ("target", Identity.Entity(target, EntityManager))), target, ent);
        return false;
    }

    /// <summary>What keeps a body from being clawed open, or null.</summary>
    public string? WhyNot(Entity<WGPrideHostComponent> ent, EntityUid target)
    {
        // Critical and unconscious are not dead.
        if (target == ent.Owner || !_mobState.IsDead(target))
            return "wg-felionoid-claw-alive";

        if (_containers.IsEntityInContainer(target))
            return "wg-felionoid-claw-inside";

        if (IsPerson(target))
        {
            if (HasComp<WGClawedOpenComponent>(target))
                return "wg-felionoid-claw-again";

            if (!IsFlesh(target))
                return "wg-felionoid-claw-metal";
        }
        else
        {
            if (!IsCarcass(target, out _))
                return "wg-felionoid-claw-metal";

            if (_prey.IsPet(target))
                return "wg-felionoid-claw-pet";
        }

        return !TryComp<WGDiedAtComponent>(target, out var died) || _timing.CurTime - died.At > ent.Comp.FreshFor
            ? "wg-felionoid-claw-old"
            : null;
    }

    /// <summary>Players and people without one alike. They are never taken apart, whatever a knife could do to them.</summary>
    private bool IsPerson(EntityUid uid)
    {
        return HasComp<HumanoidAppearanceComponent>(uid);
    }

    /// <summary>An animal that a knife could butcher.</summary>
    private bool IsCarcass(EntityUid uid, out ButcherableComponent butcher)
    {
        if (TryComp<ButcherableComponent>(uid, out var found) && found.Type == ButcheringType.Knife)
        {
            butcher = found;
            return true;
        }

        butcher = default!;
        return false;
    }

    private bool IsFlesh(EntityUid person)
    {
        return HasComp<ButcherableComponent>(person) && !_shutdown.IsMechanical(person)
               && FindPart(person, BodyPartType.Torso) is { } torso && !_traits.IsMechanical(torso);
    }

    private EntityUid? FindPart(EntityUid body, BodyPartType type)
    {
        foreach (var (part, _) in _body.GetBodyChildrenOfType(body, type))
        {
            return part;
        }

        return null;
    }

    #region People

    /// <summary>Takes a few strips off a person's body and leaves wounds. Everything they are and wear stays with them.</summary>
    private List<EntityUid> OpenPerson(Entity<WGPrideHostComponent> ent, EntityUid body)
    {
        EnsureComp<WGClawedOpenComponent>(body);
        var cuts = new List<EntityUid>();
        for (var i = 0; i < ent.Comp.PersonCuts; i++)
        {
            cuts.Add(SpawnNextToOrDrop(ent.Comp.PersonCut, body));
        }

        LeaveWound(ent.Comp, FindPart(body, BodyPartType.Torso), ent.Comp.TorsoSeverity);
        LeaveWound(ent.Comp, FindPart(body, BodyPartType.Arm), ent.Comp.ArmSeverity);
        _forensics.TransferDna(body, ent);

        var name = Identity.Entity(body, EntityManager);
        _popup.PopupEntity(Loc.GetString("wg-felionoid-claw-done", ("target", name)), body, ent, PopupType.LargeCaution);
        _adminLog.Add(LogType.Action, LogImpact.High, $"{ToPrettyString(ent.Owner):player} clawed open the body of {ToPrettyString(body):target} and took {cuts.Count} strips of flesh");
        return cuts;
    }

    /// <summary>
    /// Opens a claw wound for a medic to close. It doesn't bleed: a body that ran dry of it could no longer be shocked back to
    /// life. A part that was clawed before is left as it is.
    /// </summary>
    private void LeaveWound(WGPrideHostComponent comp, EntityUid? part, float severity)
    {
        if (part is not { } uid || _wounds.GetWounds(uid).Any(wound => wound.Comp.Prototype == comp.Wound))
            return;

        if (_wounds.CreateOrMergeWound(uid, comp.Wound, FixedPoint2.New(severity)) is { } made)
            RemComp<WoundBleedingComponent>(made);
    }

    #endregion
}
