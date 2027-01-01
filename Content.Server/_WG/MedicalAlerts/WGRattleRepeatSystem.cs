using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.Carrying;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._WG.Wolfmed.Autodoc;
using Content.Shared.Buckle.Components;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Medical.Cryogenics;
using Content.Shared.Mobs;
using Content.Shared.Movement.Pulling.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.MedicalAlerts;

/// <summary>
/// Repeats a tracking implant's call for a wearer who is still critical or dead, until someone is seeing to them or
/// their player has left the body.
/// </summary>
public sealed partial class WGRattleRepeatSystem : EntitySystem
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(5);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private TriggerSystem _trigger = default!;
    [Dependency] private WGCrewMedicSystem _medics = default!;

    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRattleRepeatComponent, ImplantRelayEvent<MobStateChangedEvent>>(OnMobState);
    }

    private void OnMobState(Entity<WGRattleRepeatComponent> ent, ref ImplantRelayEvent<MobStateChangedEvent> args)
    {
        ent.Comp.Left = args.Event.NewMobState is MobState.Critical or MobState.Dead ? ent.Comp.Repeats : 0;
        ent.Comp.Next = _timing.CurTime + ent.Comp.Interval;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + CheckInterval;
        var due = new List<Entity<WGRattleRepeatComponent>>();
        var query = EntityQueryEnumerator<WGRattleRepeatComponent>();
        while (query.MoveNext(out var uid, out var repeat))
        {
            if (repeat.Left > 0 && _timing.CurTime >= repeat.Next)
                due.Add((uid, repeat));
        }

        foreach (var implant in due)
        {
            Repeat(implant);
        }
    }

    private void Repeat(Entity<WGRattleRepeatComponent> implant)
    {
        implant.Comp.Next = _timing.CurTime + implant.Comp.Interval;
        if (CompOrNull<SubdermalImplantComponent>(implant.Owner)?.ImplantedEntity is not { } wearer
            || !WGPlayerBodySystem.IsPlayerBody(EntityManager, wearer))
        {
            implant.Comp.Left = 0;
            return;
        }

        if (InCare(wearer))
            return;

        // A jammed call isn't handled, so it doesn't use up a repeat.
        if (_trigger.Trigger(implant.Owner))
            implant.Comp.Left--;
    }

    /// <summary>
    /// Whether someone is already seeing to a body: it is being dragged or carried, or lies on a medical bed or operating
    /// table, or in a cryo pod or autodoc.
    /// </summary>
    public bool InCare(EntityUid body)
    {
        return CompOrNull<PullableComponent>(body)?.BeingPulled == true
               || HasComp<BeingCarriedComponent>(body)
               || HasComp<InsideCryoPodComponent>(body)
               || HasComp<WolfmedAutodocOccupantComponent>(body)
               || _medics.OnBed(body)
               || CompOrNull<BuckleComponent>(body)?.BuckledTo is { } strap && HasComp<OperatingTableComponent>(strap);
    }
}
