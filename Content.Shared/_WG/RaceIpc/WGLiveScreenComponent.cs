using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.Actions;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceIpc;

/// <summary>
/// A monitor for a face. What it shows is kept here and drawn over the screen marking the character wears, so the
/// marking itself never changes.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGLiveScreenComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionLiveScreen";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>The picture its owner put up, or null for the one the character came with or the mood their own screen shows.</summary>
    [DataField, AutoNetworkedField]
    public ProtoId<MarkingPrototype>? Face;

    /// <summary>What the chassis says about itself. It goes over any face until the cause is gone.</summary>
    [DataField, AutoNetworkedField]
    public WGScreenFault Fault;

    [DataField]
    public ProtoId<MarkingPrototype> LowChargeFace = "ScreenExclaim";

    [DataField]
    public ProtoId<MarkingPrototype> RebootFace = "ScreenLoading";

    [DataField]
    public ProtoId<MarkingPrototype> ShutdownFace = "ScreenBsod";

    // The same on a screen the player made, or on that of a custom body.
    [DataField]
    public ProtoId<WGVisorMoodPrototype> LowChargeMood = "WGVisorLowCharge";

    [DataField]
    public ProtoId<WGVisorMoodPrototype> RebootMood = "WGVisorReboot";

    [DataField]
    public ProtoId<WGVisorMoodPrototype> ShutdownMood = "WGVisorShutdown";

    /// <summary>Share of a full cell under which the warning shows.</summary>
    [DataField]
    public float LowCharge = 0.2f;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(3);

    /// <summary>When the face can be changed again. Server only.</summary>
    [ViewVariables]
    public TimeSpan NextChange;
}

/// <summary>What a screen shows by itself, the most serious last.</summary>
[Serializable, NetSerializable]
public enum WGScreenFault : byte
{
    None,
    LowCharge,
    Reboot,
    Shutdown,
}

/// <summary>Opens the wheel of faces on the owner's client.</summary>
public sealed partial class WGLiveScreenActionEvent : InstantActionEvent;

/// <summary>Client to server: put this face on my screen, or my own one back.</summary>
[Serializable, NetSerializable]
public sealed class WGPickScreenMessage : EntityEventArgs
{
    public ProtoId<MarkingPrototype>? Face;
}
