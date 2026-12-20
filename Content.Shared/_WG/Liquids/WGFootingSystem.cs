using Content.Shared.Inventory;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Liquids;

/// <summary>A temporary change to grip on the actual shoe or bare foot.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGFootingComponent : Component
{
    [AutoNetworkedField] public float Friction = 1f;
    [AutoNetworkedField] public float Speed = 1f;
    [AutoPausedField] public TimeSpan Until;
}

/// <summary>Use ordinary ground movement modifiers so removing the shoes removes the effect.</summary>
public sealed partial class WGFootingSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGFootingComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
        SubscribeLocalEvent<WGFootingComponent, RefreshFrictionModifiersEvent>(OnGrip);
        SubscribeLocalEvent<WGFootingComponent, InventoryRelayedEvent<RefreshMovementSpeedModifiersEvent>>(OnShoeSpeed);
        SubscribeLocalEvent<WGFootingComponent, InventoryRelayedEvent<RefreshFrictionModifiersEvent>>(OnShoeGrip);
    }

    private void OnSpeed(EntityUid uid, WGFootingComponent grip, RefreshMovementSpeedModifiersEvent args)
        => args.ModifySpeed(grip.Speed, grip.Speed);

    private void OnGrip(Entity<WGFootingComponent> ent, ref RefreshFrictionModifiersEvent args)
        => args.ModifyFriction(ent.Comp.Friction);

    private void OnShoeSpeed(Entity<WGFootingComponent> ent, ref InventoryRelayedEvent<RefreshMovementSpeedModifiersEvent> args)
        => OnSpeed(ent.Owner, ent.Comp, args.Args);

    private void OnShoeGrip(Entity<WGFootingComponent> ent, ref InventoryRelayedEvent<RefreshFrictionModifiersEvent> args)
        => args.Args.ModifyFriction(ent.Comp.Friction);
}
