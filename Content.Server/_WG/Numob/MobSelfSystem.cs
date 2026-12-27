using System.Diagnostics;
using Content.Server.Body.Systems;
using Content.Shared.Cuffs.Components;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Inventory.Events;
using Content.Shared.Mobs;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Keeps each mob's facts about its own body and gear (<see cref="MobSelfComponent"/>), from the checks numob already
/// has. They are worked out on the next read after a change to its hands, kit, state or what it pulls, and otherwise
/// at most once per <see cref="MobSelfComponent.Refresh"/>. Never per tick.
/// </summary>
public sealed partial class MobSelfSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InternalsSystem _internals = default!;
    [Dependency] private MobEvaGearSystem _gear = default!;
    [Dependency] private MobEvaSystem _eva = default!;
    [Dependency] private MobInventorySystem _inventory = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private NumobSystem _numob = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobSelfComponent, DidEquipHandEvent>((uid, comp, args) =>
        {
            Stale(comp);
            TraceHand(uid, "into", args.Equipped, args.Hand.Location.ToString());
        });
        SubscribeLocalEvent<MobSelfComponent, DidUnequipHandEvent>((uid, comp, args) =>
        {
            Stale(comp);
            TraceHand(uid, "out of", args.Unequipped, args.Hand.Location.ToString());
        });
        SubscribeLocalEvent<MobSelfComponent, DidEquipEvent>((uid, comp, _) => Stale(comp));
        SubscribeLocalEvent<MobSelfComponent, DidUnequipEvent>((uid, comp, _) => Stale(comp));
        SubscribeLocalEvent<MobSelfComponent, MobStateChangedEvent>((uid, comp, _) => Stale(comp));
        SubscribeLocalEvent<MobSelfComponent, CuffedStateChangeEvent>((Entity<MobSelfComponent> ent, ref CuffedStateChangeEvent _) => Stale(ent.Comp));
        SubscribeLocalEvent<MobSelfComponent, PullStartedMessage>((uid, comp, _) => Stale(comp));
        SubscribeLocalEvent<MobSelfComponent, PullStoppedMessage>((uid, comp, _) => Stale(comp));
    }

    private static void Stale(MobSelfComponent comp)
    {
        comp.Until = TimeSpan.Zero;
    }

    /// <summary>Traces an item going into or out of a hand, with the nearest content methods that did it.</summary>
    private void TraceHand(EntityUid uid, string way, EntityUid item, string hand)
    {
        if (!_numob.Tracing)
            return;

        var proto = MetaData(item).EntityPrototype?.ID ?? "-";
        _numob.TraceNote(uid, "hand", $"{proto} ({GetNetEntity(item).Id}) {way} {hand}, by {Callers()}");
    }

    /// <summary>Up to four content methods on the call stack, nearest first, past the hands and event code.</summary>
    private static string Callers()
    {
        var frames = new StackTrace(2, false).GetFrames();
        var found = new List<string>(4);
        foreach (var frame in frames)
        {
            if (frame.GetMethod() is not { DeclaringType: { } type } method)
                continue;

            var space = type.Namespace ?? string.Empty;
            if (!space.StartsWith("Content.") || space.StartsWith("Content.Shared.Hands")
                || space.StartsWith("Content.Server.Hands") || space.StartsWith("Content.Shared.Inventory.VirtualItem")
                || type == typeof(MobSelfSystem))
                continue;

            // Lambdas and async state machines carry the method name inside angle brackets.
            var name = type.DeclaringType != null && type.Name.StartsWith('<') ? type.DeclaringType.Name : type.Name;
            found.Add($"{name}.{method.Name}");
            if (found.Count == 4)
                break;
        }

        return found.Count == 0 ? "-" : string.Join(" < ", found);
    }

    /// <summary>Whether the mob can do all of these now. A mob that keeps no such facts can.</summary>
    public bool Can(Entity<MobSelfComponent?> mob, MobAbility abilities)
    {
        return abilities == MobAbility.None
               || !Resolve(mob, ref mob.Comp, false)
               || (Read((mob.Owner, mob.Comp)) & abilities) == abilities;
    }

    /// <summary>The abilities among these the mob lacks now.</summary>
    public MobAbility Lacks(Entity<MobSelfComponent?> mob, MobAbility abilities)
    {
        return Resolve(mob, ref mob.Comp, false) ? abilities & ~Read((mob.Owner, mob.Comp)) : MobAbility.None;
    }

    /// <summary>How hurt the mob is. Fine for a mob that keeps no such facts.</summary>
    public MobHurtBand Hurt(Entity<MobSelfComponent?> mob)
    {
        if (!Resolve(mob, ref mob.Comp, false))
            return MobHurtBand.Fine;

        Read((mob.Owner, mob.Comp));
        return mob.Comp.Hurt;
    }

    private MobAbility Read(Entity<MobSelfComponent> mob)
    {
        var now = _timing.CurTime;
        var comp = mob.Comp;
        if (now < comp.Until)
            return comp.Abilities;

        comp.Until = now + comp.Refresh;
        var uid = mob.Owner;
        var can = MobAbility.None;
        if (TryComp<HandsComponent>(uid, out var hands) && hands.Count > 0 && !_numob.IsRestrained(uid))
        {
            can |= MobAbility.Hands;
            if (hands.CountFreeHands() > 0)
                can |= MobAbility.FreeHand;
        }

        var hurt = _numob.Hurt(uid);
        comp.Hurt = _numob.IsDowned(uid) ? MobHurtBand.Down
            : hurt >= comp.BadlyHurtAt ? MobHurtBand.BadlyHurt
            : hurt >= comp.HurtAt ? MobHurtBand.Hurt
            : MobHurtBand.Fine;
        if (comp.Hurt != MobHurtBand.Down && _numob.CanWalk(uid))
            can |= MobAbility.Walks;

        if (!TryComp<MobSensesComponent>(uid, out var senses)
            || senses.DarkSightRange >= senses.VisionRange
            || _senses.Brightness(uid, senses.LightRange, now, senses.WellLit) >= senses.WellLit)
            can |= MobAbility.Sees;

        if (_eva.IsImmune(uid) || _internals.AreInternalsWorking(uid) || _eva.InBreathableAir(uid, comp.FoulAir))
            can |= MobAbility.Breathes;

        if (_eva.IsImmune(uid) || _gear.IsSealed(uid))
            can |= MobAbility.Sealed;

        if (_numob.CanMoveInSpace(uid))
            can |= MobAbility.SpaceMoves;

        if (!_inventory.IsUnarmed(uid))
            can |= MobAbility.Armed;

        if (TryComp<PullerComponent>(uid, out var puller) && puller.Pulling != null)
            can |= MobAbility.Burdened;

        comp.Abilities = can;
        return can;
    }
}
