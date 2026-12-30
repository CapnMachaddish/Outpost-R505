using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Storage.Components;

namespace Content.Shared._WG.RaceOni.ShoulderLoad;

/// <summary>The parts of carrying a crate the client predicts: the slow walk, and a lid that stays shut.</summary>
public sealed partial class WGShoulderRulesSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShoulderingComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
        SubscribeLocalEvent<WGShoulderedComponent, StorageOpenAttemptEvent>(OnOpenAttempt);
    }

    private void OnSpeed(Entity<WGShoulderingComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        args.ModifySpeed(ent.Comp.Speed, ent.Comp.Speed);
    }

    /// <summary>Only the carrier is stopped. Anyone who turns up inside can still get out, and the crate comes down first.</summary>
    private void OnOpenAttempt(Entity<WGShoulderedComponent> ent, ref StorageOpenAttemptEvent args)
    {
        if (args.Cancelled || args.User != ent.Comp.Carrier)
            return;

        args.Cancelled = true;
        if (!args.Silent)
            _popup.PopupClient(Loc.GetString("wg-oni-shoulder-open"), args.User, args.User);
    }
}
