using Content.Shared._WG.ArmorSpecialization;
using Content.Shared.Doors.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Shared._WG.RaceCanine.CollarDrag;

/// <summary>What dragging by the collar allows, on both sides: no slowdown, no fighting, and hands for doors only.</summary>
public sealed partial class WGCollarDragLimitsSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private PullingSystem _pulling = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCollarDragComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<WGCollarDragComponent, InteractionAttemptEvent>(OnInteract);
        SubscribeLocalEvent<WGCollarDragComponent, UseAttemptEvent>(OnUse);
        SubscribeLocalEvent<WGCollarDragComponent, AttackAttemptEvent>(OnAttack);
        SubscribeLocalEvent<WGCollarDragComponent, ShotAttemptedEvent>(OnShoot);
        SubscribeLocalEvent<WGCollarDragComponent, ThrowAttemptEvent>(OnThrow);
    }

    /// <summary>Undoes what pulling takes off, unless a haul frame does already.</summary>
    private void OnRefreshSpeed(Entity<WGCollarDragComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (!TryComp<PullerComponent>(ent, out var puller) || puller.Pulling != ent.Comp.Friend
            || _inventory.TryGetSlotEntity(ent, "outerClothing", out var suit) && HasComp<WGHaulFrameComponent>(suit))
            return;

        var (walk, sprint) = _pulling.WgDragModifiers(ent, puller, ent.Comp.Friend);
        if (walk > 0f && sprint > 0f)
            args.ModifySpeed(MathF.Max(1f, 1f / walk), MathF.Max(1f, 1f / sprint));
    }

    private void OnInteract(Entity<WGCollarDragComponent> ent, ref InteractionAttemptEvent args)
    {
        if (args.Target is { } target && target != ent.Owner && target != ent.Comp.Friend && !HasComp<DoorComponent>(target))
            args.Cancelled = true;
    }

    private void OnUse(Entity<WGCollarDragComponent> ent, ref UseAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnAttack(Entity<WGCollarDragComponent> ent, ref AttackAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnShoot(Entity<WGCollarDragComponent> ent, ref ShotAttemptedEvent args)
    {
        args.Cancel();
    }

    private void OnThrow(Entity<WGCollarDragComponent> ent, ref ThrowAttemptEvent args)
    {
        args.Cancel();
    }
}
