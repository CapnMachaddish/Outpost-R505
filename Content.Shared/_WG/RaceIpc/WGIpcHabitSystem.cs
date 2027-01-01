using Content.Shared._WG.ArmorSpecialization;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;

namespace Content.Shared._WG.RaceIpc;

/// <summary>The habits that change how a chassis moves and works, shared so its client predicts the same speed.</summary>
public sealed partial class WGIpcHabitSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedEntityStorageSystem _storage = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGIpcHabitComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<WGIpcHabitComponent, IsWeightlessEvent>(OnIsWeightless);
        // After what is worn has had its say, so that a servo suit doesn't hide the price.
        SubscribeLocalEvent<WGIpcHabitComponent, WGToolSpeedEvent>(OnToolSpeed, after: new[] { typeof(InventorySystem) });
    }

    private void OnRefreshSpeed(Entity<WGIpcHabitComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Active == WGIpcHabit.Grip && ent.Comp.Gripping)
            args.ModifySpeed(ent.Comp.GripSpeed, ent.Comp.GripSpeed);

        if (ent.Comp.Active == WGIpcHabit.Haul)
            UndoDrag(ent, args);
    }

    /// <summary>Takes back what a crate or a locker costs, and no more. A haul frame does the same, so the two don't add up.</summary>
    private void UndoDrag(EntityUid uid, RefreshMovementSpeedModifiersEvent args)
    {
        if (!TryComp<PullerComponent>(uid, out var puller) || puller.Pulling is not { } load || !IsCrate(load)
            || _inventory.TryGetSlotEntity(uid, "outerClothing", out var suit) && HasComp<WGHaulFrameComponent>(suit))
            return;

        var (walk, sprint) = _pulling.WgDragModifiers(uid, puller, load);
        if (walk > 0f && sprint > 0f)
            args.ModifySpeed(MathF.Max(1f, 1f / walk), MathF.Max(1f, 1f / sprint));
    }

    private bool IsCrate(EntityUid load)
    {
        SharedEntityStorageComponent? storage = null;
        return _storage.ResolveStorage(load, ref storage);
    }

    private void OnIsWeightless(Entity<WGIpcHabitComponent> ent, ref IsWeightlessEvent args)
    {
        if (args.Handled || ent.Comp.Active != WGIpcHabit.Grip || !ent.Comp.Gripping
            || !_gravity.EntityOnGravitySupportingGridOrMap(ent.Owner))
            return;

        args.IsWeightless = false;
        args.Handled = true;
    }

    private void OnToolSpeed(Entity<WGIpcHabitComponent> ent, ref WGToolSpeedEvent args)
    {
        if (ent.Comp.Active == WGIpcHabit.Haul)
            args.Multiplier *= ent.Comp.HaulToolSpeed;
    }
}
