using Content.Shared.Ghost;
using Content.Shared.Interaction.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Storage;
using Robust.Shared.Containers;

namespace Content.Shared._WG.RaceSlime;

/// <summary>
/// Keeps hands out of a firm body on both sides: its window opens only for those who worked their way in, and nothing
/// goes in past it. A body that is out, cuffed or down is never firm, whatever it was before.
/// </summary>
public sealed partial class WGFirmBodySystem : EntitySystem
{
    [Dependency] private WGSlimeReadySystem _ready = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGFirmBodyComponent, BoundUserInterfaceMessageAttempt>(OnWindowMessage);
        SubscribeLocalEvent<WGFirmBodyComponent, ContainerIsInsertingAttemptEvent>(OnInsertAttempt);
        SubscribeLocalEvent<WGFirmBodyComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
    }

    /// <summary>Whether the body holds firm at this moment.</summary>
    public bool HoldsFirm(Entity<WGFirmBodyComponent> ent)
    {
        return ent.Comp.Firm && _ready.CanAct(ent);
    }

    private void OnWindowMessage(Entity<WGFirmBodyComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey is not StorageComponent.StorageUiKey.Key || args.Message is not OpenBoundInterfaceMessage ||
            ent.Comp.Reached.Contains(args.Actor) || !HoldsFirm(ent) ||
            // Ghosts only look, and admins reach through anything.
            HasComp<GhostComponent>(args.Actor) || HasComp<BypassInteractionChecksComponent>(args.Actor))
            return;

        args.Cancel();
        var blocked = new WGReachBlockedEvent(args.Actor);
        RaiseLocalEvent(ent, ref blocked);
    }

    private void OnInsertAttempt(Entity<WGFirmBodyComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID == StorageComponent.ContainerId && ent.Comp.Reached.Count == 0 && HoldsFirm(ent))
            args.Cancel();
    }

    private void OnRefreshSpeed(Entity<WGFirmBodyComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Firm)
            args.ModifySpeed(ent.Comp.SpeedModifier, ent.Comp.SpeedModifier);
    }
}
