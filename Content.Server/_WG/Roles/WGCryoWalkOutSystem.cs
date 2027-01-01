using Content.Server._NF.CryoSleep;
using Content.Shared.Bed.Sleep;
using Content.Shared.DoAfter;
using Content.Shared.Movement.Events;

namespace Content.Server._WG.Roles;

/// <summary>Lets someone who woke up in a cryosleep pod walk out of it, as from other pods.</summary>
public sealed partial class WGCryoWalkOutSystem : EntitySystem
{
    [Dependency] private CryoSleepSystem _cryo = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CryoSleepComponent, ContainerRelayMovementEntityEvent>(OnRelayMovement);
    }

    private void OnRelayMovement(Entity<CryoSleepComponent> pod, ref ContainerRelayMovementEntityEvent args)
    {
        // While the pod still waits to store them, its dialog asks whether to stay: a key held on the way in isn't an answer.
        if (HasComp<SleepingComponent>(args.Entity)
            || _doAfter.GetStatus(pod.Comp.CryosleepDoAfter) == DoAfterStatus.Running)
            return;

        _cryo.EjectBody(pod, pod.Comp, args.Entity);
    }
}
