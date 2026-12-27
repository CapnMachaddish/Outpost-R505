using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Shuttles.Components;

namespace Content.Server.Physics.Controllers;

/// <summary>Lets go of the keys the server still holds down for a player it no longer hears from.</summary>
public sealed partial class MoverController
{
    /// <summary>Releases an entity's movement and helm keys, and those of whatever it steers. Walk stays, as it can be a toggle.</summary>
    public void WgReleaseHeldInput(EntityUid uid)
    {
        if (TryComp<PilotComponent>(uid, out var pilot))
            pilot.HeldButtons = ShuttleButtons.None;

        if (MoverQuery.TryGetComponent(uid, out var mover))
            SetMoveInput((uid, mover), mover.HeldMoveButtons & MoveButtons.Walk);

        if (TryComp<RelayInputMoverComponent>(uid, out var relay) && MoverQuery.TryGetComponent(relay.RelayEntity, out var relayed))
            SetMoveInput((relay.RelayEntity, relayed), relayed.HeldMoveButtons & MoveButtons.Walk);
    }
}