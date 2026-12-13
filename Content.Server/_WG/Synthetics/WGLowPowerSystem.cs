using System.Linq;
using Content.Server._EinsteinEngines.Silicon.Death;
using Content.Shared._WG.Synthetics;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Timing;

namespace Content.Server._WG.Synthetics;

/// <summary>
/// Low power: a synthetic chassis with an empty cell, or none, stays up and conscious but crawls and runs one arm.
/// The shutdown system reports the power state here; this keeps the one powered arm and lets the owner switch it.
/// </summary>
public sealed partial class WGLowPowerSystem : SharedWGSyntheticsSystem
{
    /// <summary>How long after a switch the powered arm can be switched again.</summary>
    public static readonly TimeSpan SwitchCooldown = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(0.5);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGChassisIsolationSystem _isolation = default!;

    private TimeSpan _nextSweep;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLowPowerComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<SiliconDownOnDeadComponent, SiliconChargeDyingEvent>(OnChargeDying);
    }

    /// <summary>
    /// An IPC with no cell is reported dead again every tick. Only the first goes through: a repeat would save the
    /// weakened damage set as the one to give back, and the chassis would stay weakened once the cell is back.
    /// </summary>
    private void OnChargeDying(EntityUid uid, SiliconDownOnDeadComponent comp, SiliconChargeDyingEvent args)
    {
        if (comp.Dead)
            args.Cancel();
    }

    /// <summary>
    /// Puts a synthetic body on low power or takes it off. False, and nothing done, for a body that is not synthetic.
    /// </summary>
    public bool SetLowPower(EntityUid body, bool low)
    {
        if (!low)
        {
            Exit(body);
            return true;
        }

        if (TerminatingOrDeleted(body) || !IsSynthetic(body))
            return false;

        if (HasComp<WGLowPowerComponent>(body))
            return true;

        var comp = AddComp<WGLowPowerComponent>(body);
        comp.PoweredArm = PickArm(body);
        Dirty(body, comp);
        Reconcile((body, comp));
        _speed.RefreshMovementSpeedModifiers(body);
        _popup.PopupEntity(Loc.GetString("wg-low-power-enter"), body, body, PopupType.LargeCaution);
        return true;
    }

    private void Exit(EntityUid body)
    {
        if (!HasComp<WGLowPowerComponent>(body))
            return;

        if (TerminatingOrDeleted(body))
        {
            RemComp<WGLowPowerComponent>(body);
            return;
        }

        foreach (var (hand, _) in _body.GetBodyChildrenOfType(body, BodyPartType.Hand).ToList())
            _isolation.TryRestorePower(hand);

        foreach (var (arm, _) in _body.GetBodyChildren(body).ToList())
            _isolation.TryRestorePower(arm);

        RemComp<WGLowPowerComponent>(body);
        _speed.RefreshMovementSpeedModifiers(body);
        _popup.PopupEntity(Loc.GetString("wg-low-power-exit"), body, body);
    }

    /// <summary>Routes the power to another arm, once the last switch has settled.</summary>
    public bool TrySwitchArm(Entity<WGLowPowerComponent?> body, EntityUid arm)
    {
        if (!Resolve(body, ref body.Comp, false) || body.Comp.PoweredArm == arm || Arms(body).All(own => own.Id != arm))
            return false;

        if (_timing.CurTime < body.Comp.NextSwitch)
        {
            _popup.PopupEntity(Loc.GetString("wg-low-power-switch-cooldown"), body, body);
            return false;
        }

        body.Comp.PoweredArm = arm;
        body.Comp.NextSwitch = _timing.CurTime + SwitchCooldown;
        Dirty(body);
        Reconcile((body, body.Comp));
        _popup.PopupEntity(Loc.GetString("wg-low-power-switched", ("part", arm)), body, body);
        return true;
    }

    /// <summary>
    /// What there is to power on a body: its arms, and all else that holds things without hanging from one, such as a
    /// custom body's tail or the hand on its torso. A part that is cut holds nothing, and is told by that.
    /// </summary>
    private List<(EntityUid Id, BodyPartComponent Component)> Arms(EntityUid body)
    {
        var holders = _body.WgHolders(body).Select(holder => holder.Id).ToHashSet();
        return _body.GetBodyChildren(body)
            .Where(part => part.Component.PartType == BodyPartType.Arm
                || (holders.Contains(part.Id) || HasComp<WGLowPowerPartComponent>(part.Id)) && ArmOf(part.Id) == null)
            .ToList();
    }

    /// <summary>The arm whose hand is active, else the first arm with a hand, else the first arm.</summary>
    private EntityUid? PickArm(EntityUid body)
    {
        var arms = Arms(body);
        if (arms.Count == 0)
            return null;

        // Review: an arm the player isolated on purpose is the last choice, not the first.
        var free = arms.Where(arm => !_isolation.IsUserIsolated(arm.Id)).ToList();
        if (free.Count > 0)
            arms = free;

        if (CompOrNull<HandsComponent>(body)?.ActiveHand is { } active)
        {
            // A custom body may have several arms on a side.
            foreach (var (hand, part) in _body.GetBodyChildrenOfType(body, BodyPartType.Hand))
            {
                if (part.ParentSlot is { } slot && SharedBodySystem.GetPartSlotContainerId(slot.Id) == active.Name
                    && ArmOf(hand) is { } own && arms.Any(arm => arm.Id == own))
                    return own;
            }

            // Or it is the hand, or whatever else holds things, itself.
            if (_body.WgPartOf(body, active.Name) is { } holder && arms.Any(arm => arm.Id == holder))
                return holder;

            var side = active.Location switch
            {
                HandLocation.Left => BodyPartSymmetry.Left,
                HandLocation.Right => BodyPartSymmetry.Right,
                _ => BodyPartSymmetry.None,
            };

            foreach (var (arm, part) in arms)
            {
                if (part.Symmetry == side)
                    return arm;
            }
        }

        foreach (var (arm, part) in arms)
        {
            if (part.PartType != BodyPartType.Arm)
                return arm;

            if (_body.GetBodyPartChildren(arm, part).Any(child => child.Component.PartType == BodyPartType.Hand && ArmOf(child.Id) == arm))
                return arm;
        }

        return arms[0].Id;
    }

    /// <summary>The arm a part hangs from, if any: the nearest, where arms hang from arms.</summary>
    private EntityUid? ArmOf(EntityUid part)
    {
        for (var on = _body.GetParentPartOrNull(part); on is { } carrier; on = _body.GetParentPartOrNull(carrier))
        {
            if (CompOrNull<BodyPartComponent>(carrier)?.PartType == BodyPartType.Arm)
                return carrier;
        }

        return null;
    }

    /// <summary>
    /// Every arm but the powered one is cut; the powered one is not. The power passes through what it hangs from, so
    /// arms among that are on with their hands cut. A powered arm that came off is replaced.
    /// </summary>
    private void Reconcile(Entity<WGLowPowerComponent> ent)
    {
        var arms = Arms(ent);
        if (ent.Comp.PoweredArm is not { } powered || arms.All(arm => arm.Id != powered))
        {
            ent.Comp.PoweredArm = PickArm(ent);
            Dirty(ent);
        }

        var carriers = new HashSet<EntityUid>();
        for (var on = ent.Comp.PoweredArm is { } part ? _body.GetParentPartOrNull(part) : null; on is { } carrier; on = _body.GetParentPartOrNull(carrier))
        {
            carriers.Add(carrier);
        }

        // Hands go back on before their arms go off, so that those take them along, and off once their arms are on.
        var changed = false;
        var hands = _body.GetBodyChildrenOfType(ent, BodyPartType.Hand)
            .Where(hand => arms.All(arm => arm.Id != hand.Id))
            .ToLookup(hand => ArmOf(hand.Id) is { } own && own != ent.Comp.PoweredArm && carriers.Contains(own));
        foreach (var (hand, _) in hands[false])
        {
            changed |= _isolation.TryRestorePower(hand);
        }

        foreach (var (limb, _) in arms)
        {
            changed |= limb == ent.Comp.PoweredArm || carriers.Contains(limb)
                ? _isolation.TryRestorePower(limb)
                : _isolation.TryCutPower(limb);
        }

        foreach (var (hand, _) in hands[true])
        {
            changed |= _isolation.TryCutPower(hand);
        }

        if (changed)
            _speed.RefreshMovementSpeedModifiers(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextSweep)
            return;

        _nextSweep = _timing.CurTime + SweepInterval;
        var stale = new List<EntityUid>();
        var live = new List<Entity<WGLowPowerComponent>>();
        var query = EntityQueryEnumerator<WGLowPowerComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (TerminatingOrDeleted(uid) || !IsSynthetic(uid))
                stale.Add(uid);
            else
                live.Add((uid, comp));
        }

        foreach (var uid in stale)
            Exit(uid);

        // A limb put back on while unpowered is cut like the rest.
        foreach (var ent in live)
            Reconcile(ent);
    }

    private void OnGetVerbs(Entity<WGLowPowerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.User != ent.Owner || !args.CanInteract)
            return;

        foreach (var (arm, _) in Arms(ent))
        {
            if (arm == ent.Comp.PoweredArm)
                continue;

            var target = arm;
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("wg-low-power-verb-switch", ("part", target)),
                Act = () => TrySwitchArm(ent.Owner, target),
            });
        }
    }
}
