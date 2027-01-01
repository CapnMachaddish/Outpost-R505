using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Interaction.Events;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._WG.RaceSkrell.StillPoint;

/// <summary>Sits down and holds the Still Point, or lets it go.</summary>
public sealed partial class WGSkrellStillPointActionEvent : InstantActionEvent;

/// <summary>Lets the Still Point go from the alert that shows it.</summary>
public sealed partial class WGLeaveStillPointAlertEvent : BaseAlertEvent;

/// <summary>A Skrell who holds the Still Point now. It can't fight or use tools meanwhile.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGSkrellHoldingStillComponent : Component
{
    /// <summary>Where it sits. Moving away from there ends it.</summary>
    [ViewVariables]
    public EntityCoordinates At;

    /// <summary>The ring everyone sees on the floor. Known to the server only.</summary>
    [ViewVariables]
    public EntityUid? Ring;
}

/// <summary>Keeps the hands of a Skrell who holds the Still Point idle, on both sides so the client predicts it.</summary>
public sealed partial class WGSkrellIdleHandsSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSkrellHoldingStillComponent, InteractionAttemptEvent>(OnInteractionAttempt);
        SubscribeLocalEvent<WGSkrellHoldingStillComponent, UseAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGSkrellHoldingStillComponent, AttackAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGSkrellHoldingStillComponent, ThrowAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGSkrellHoldingStillComponent, ShotAttemptedEvent>(OnShotAttempt);
    }

    private void OnInteractionAttempt(Entity<WGSkrellHoldingStillComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnAttempt(Entity<WGSkrellHoldingStillComponent> ent, ref UseAttemptEvent args) => args.Cancel();

    private void OnAttempt(Entity<WGSkrellHoldingStillComponent> ent, ref AttackAttemptEvent args) => args.Cancel();

    private void OnAttempt(Entity<WGSkrellHoldingStillComponent> ent, ref ThrowAttemptEvent args) => args.Cancel();

    private void OnShotAttempt(Entity<WGSkrellHoldingStillComponent> ent, ref ShotAttemptedEvent args)
    {
        args.Cancel();
    }
}
