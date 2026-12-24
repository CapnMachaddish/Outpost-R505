using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceIpc;

/// <summary>
/// The working habit of the maker whose limbs a chassis has fitted, and the numbers behind each habit. On every IPC, and
/// it does nothing until a kit is fitted.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGIpcHabitComponent : Component
{
    [DataField, AutoNetworkedField]
    public WGIpcHabit Active;

    /// <summary>Whether gripping legs hold on now.</summary>
    [DataField, AutoNetworkedField]
    public bool Gripping;

    /// <summary>Haul: how fast hand tools work.</summary>
    [DataField]
    public float HaulToolSpeed = 0.8f;

    /// <summary>Grip: speed while holding on. Magboots leave 0.85 to 0.9.</summary>
    [DataField]
    public float GripSpeed = 0.6f;

    [DataField]
    public EntProtoId GripAction = "WGActionIpcGrip";

    /// <summary>Touch: how much of the usual damage takes a hand off.</summary>
    [DataField]
    public float TouchHandToughness = 0.75f;

    [DataField]
    public TimeSpan TouchTime = TimeSpan.FromSeconds(3);

    [DataField]
    public EntProtoId LampAction = "WGActionIpcLamp";

    [DataField]
    public EntProtoId LampPrototype = "WGIpcWristLamps";

    /// <summary>Lamp: charge a second while lit, half of what the chassis itself uses.</summary>
    [DataField]
    public float LampDraw = 0.33f;

    /// <summary>Snap: how much longer a limb takes to put back on.</summary>
    [DataField]
    public float SnapDelay = 2f;

    /// <summary>Thrift: the share of its usual charge the chassis uses.</summary>
    [DataField]
    public float ThriftDraw = 0.8f;

    /// <summary>Thrift: how much longer filling the cell takes while it is in the body, whatever fills it.</summary>
    [DataField]
    public float ThriftFillTime = 2f;

    [DataField]
    public SoundSpecifier BraceSteps = new SoundCollectionSpecifier("FootstepHeavy");

    /// <summary>The action a habit gives. Server only.</summary>
    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>The lights, while they are on. Server only.</summary>
    [ViewVariables]
    public EntityUid? Lamp;

    /// <summary>The hands Touch has weakened, on the body or off it. Server only.</summary>
    [ViewVariables]
    public HashSet<EntityUid> WeakHands = new();

    /// <summary>What the chassis used and how fast it filled before Thrift. Server only.</summary>
    [ViewVariables]
    public (float Draw, float FillTime)? BeforeThrift;
}

/// <summary>Gripping legs take hold of the hull, or let go.</summary>
public sealed partial class WGIpcGripActionEvent : InstantActionEvent;

/// <summary>The lights in the wrists go on or off.</summary>
public sealed partial class WGIpcLampActionEvent : InstantActionEvent;

/// <summary>Raised on a maker's kit once its owner has fitted it.</summary>
[Serializable, NetSerializable]
public sealed partial class WGFitMakerKitDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on an IPC once its hands have been on someone long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGIpcTouchDoAfterEvent : SimpleDoAfterEvent;
