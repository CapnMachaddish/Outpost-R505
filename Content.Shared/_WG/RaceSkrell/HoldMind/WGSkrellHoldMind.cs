using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.RaceSkrell.HoldMind;

/// <summary>Lays a hand on a dying person's head, or lets go of them.</summary>
public sealed partial class WGSkrellHoldMindActionEvent : EntityTargetActionEvent;

/// <summary>Lets go from the alert that shows how long the hold can last.</summary>
public sealed partial class WGLetMindGoAlertEvent : BaseAlertEvent;

/// <summary>A Skrell who holds a dying person's mind and can only walk meanwhile.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class WGSkrellHoldingMindComponent : Component
{
    [ViewVariables]
    public EntityUid Patient;

    /// <summary>There is no living brain under the hand. The Skrell finds out when the time is up.</summary>
    [ViewVariables]
    public bool Empty;

    /// <summary>Their brain was running out of air when the hold began. Known to the server only.</summary>
    [ViewVariables]
    public bool Dying;

    /// <summary>The longest this hold can go on.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;
}

/// <summary>Keeps a Skrell to a walk while it holds someone's mind.</summary>
public sealed partial class WGSkrellHoldingPaceSystem : EntitySystem
{
    [Dependency] private MovementSpeedModifierSystem _movement = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSkrellHoldingMindComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGSkrellHoldingMindComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
    }

    private void OnStartup(Entity<WGSkrellHoldingMindComponent> ent, ref ComponentStartup args)
    {
        _movement.RefreshMovementSpeedModifiers(ent);
    }

    private void OnRefreshSpeed(Entity<WGSkrellHoldingMindComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running && TryComp<MovementSpeedModifierComponent>(ent, out var move)
            && move.BaseSprintSpeed > move.BaseWalkSpeed)
            args.ModifySpeed(1f, move.BaseWalkSpeed / move.BaseSprintSpeed);
    }
}
