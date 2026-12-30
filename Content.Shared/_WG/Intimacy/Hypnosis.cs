using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Intimacy;

/// <summary>Eyes that put someone who opted in under for a while.</summary>
[RegisterComponent]
public sealed partial class WGHypnoticEyesComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionHypnotize";

    [DataField]
    public EntityUid? ActionEntity;

    [DataField]
    public EntProtoId SuggestAction = "WGActionSuggest";

    [DataField]
    public EntityUid? SuggestActionEntity;

    /// <summary>How long the two have to look at each other.</summary>
    [DataField]
    public TimeSpan Gaze = TimeSpan.FromSeconds(4);

    /// <summary>How near they have to be for that.</summary>
    [DataField]
    public float Range = 3f;

    /// <summary>How long somebody who snapped out is left alone by these eyes.</summary>
    [DataField]
    public TimeSpan Rest = TimeSpan.FromMinutes(2);

    [ViewVariables]
    public readonly Dictionary<EntityUid, TimeSpan> RestUntil = new();
}

/// <summary>What a trance does at one depth.</summary>
/// <param name="After">How long it has to hold to get this deep.</param>
/// <param name="Speed">What their speed is multiplied by.</param>
/// <param name="Limit">The arousal it stops at.</param>
public readonly record struct WGTranceDepth(TimeSpan After, float Speed, int Limit);

/// <summary>
/// Somebody under hypnotic eyes. It lasts until one of the two ends it or something breaks it. Only their own client is
/// told, and they can end it at any moment.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGEntrancedComponent : Component
{
    public override bool SendOnlyToOwner => true;

    public static readonly WGTranceDepth[] Depths =
    {
        new(TimeSpan.Zero, 0.5f, 20),
        new(TimeSpan.FromSeconds(60), 0.3f, 35),
        new(TimeSpan.FromSeconds(180), 0.15f, 50),
    };

    /// <summary>How deep they are, as an index into the depths.</summary>
    [DataField, AutoNetworkedField]
    public int Depth;

    /// <summary>The hypnotist, whom they can't look away from.</summary>
    [DataField, AutoNetworkedField]
    public NetEntity Gaze;

    /// <summary>Until when they were told to stay where they are.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan? StillUntil;

    /// <summary>How fast they turn to the hypnotist, in radians a second.</summary>
    [DataField]
    public float TurnSpeed = 7f;

    /// <summary>How far they can get from the eyes and still be held.</summary>
    [DataField]
    public float Leash = 10f;

    /// <summary>How long they can be out of sight before it breaks.</summary>
    [DataField]
    public TimeSpan Grace = TimeSpan.FromSeconds(60);

    /// <summary>Arousal it adds at each interval.</summary>
    [DataField]
    public int Gain = 1;

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(5);

    /// <summary>How often a line tells them what it feels like.</summary>
    [DataField]
    public TimeSpan LineInterval = TimeSpan.FromSeconds(40);

    [ViewVariables]
    public EntityUid Source;

    /// <summary>The organ that did it.</summary>
    [ViewVariables]
    public EntityUid Eyes;

    /// <summary>How long it has held, not counting time out of sight.</summary>
    [ViewVariables]
    public TimeSpan Held;

    /// <summary>When they lost sight of each other, if they did.</summary>
    [ViewVariables]
    public TimeSpan? Apart;

    [ViewVariables]
    public TimeSpan NextCheck;

    [ViewVariables]
    public TimeSpan NextPulse;

    [ViewVariables]
    public TimeSpan NextLine;
}

public sealed partial class WGHypnotizeActionEvent : EntityTargetActionEvent;

/// <summary>Puts words in the head of everybody under these eyes.</summary>
public sealed partial class WGSuggestActionEvent : InstantActionEvent;

/// <summary>The entranced player snaps out of it.</summary>
public sealed partial class WGSnapOutAlertEvent : BaseAlertEvent;

[Serializable, NetSerializable]
public sealed partial class WGHypnotizeDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Slows the entranced and keeps them facing the hypnotist, on their client as well.</summary>
public sealed partial class TranceBodySystem : EntitySystem
{
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private RotateToFaceSystem _rotate = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>How far off they can be before they turn.</summary>
    private static readonly Angle Tolerance = Angle.FromDegrees(2);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGEntrancedComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGEntrancedComponent, ComponentRemove>(OnRemove);
        SubscribeLocalEvent<WGEntrancedComponent, RefreshMovementSpeedModifiersEvent>(OnRefresh);
    }

    private void OnStartup(Entity<WGEntrancedComponent> ent, ref ComponentStartup args)
    {
        _speed.RefreshMovementSpeedModifiers(ent);
    }

    private void OnRemove(Entity<WGEntrancedComponent> ent, ref ComponentRemove args)
    {
        if (!TerminatingOrDeleted(ent))
            _speed.RefreshMovementSpeedModifiers(ent);
    }

    private void OnRefresh(Entity<WGEntrancedComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        var speed = ent.Comp.StillUntil != null ? 0f : WGEntrancedComponent.Depths[ent.Comp.Depth].Speed;
        args.ModifySpeed(speed, speed);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<WGEntrancedComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var trance, out var xform))
        {
            if (!TryGetEntity(trance.Gaze, out var gaze) || !TryComp(gaze, out TransformComponent? there) || there.MapID != xform.MapID)
                continue;

            var toward = _transform.GetWorldPosition(there) - _transform.GetWorldPosition(xform);
            if (toward.LengthSquared() < 0.01f)
                continue;

            var goal = toward.ToWorldAngle();
            if (Math.Abs(Angle.ShortestDistance(_transform.GetWorldRotation(xform), goal).Theta) > Tolerance.Theta)
                _rotate.TryRotateTo(uid, goal, frameTime, Tolerance, trance.TurnSpeed, xform);
        }
    }
}
