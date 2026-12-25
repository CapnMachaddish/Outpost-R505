using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.HelmLink;

/// <summary>A machine body that can plug into a ship's helm, and what that costs it. On the mob prototypes and the Synthetic biotype.</summary>
[RegisterComponent]
public sealed partial class WGHelmPortComponent : Component
{
    /// <summary>Charge a second the link takes from the body's cell, on top of its own draw. It ends when the cell can't pay.</summary>
    [DataField]
    public float Draw;

    /// <summary>How long the body is dazed after coming off, however that happened.</summary>
    [DataField]
    public TimeSpan Daze;

    /// <summary>What the daze multiplies its walking and running speed by.</summary>
    [DataField]
    public float DazeSpeed = 0.7f;

    /// <summary>Stamina damage that comes with the daze. It never knocks the body down by itself.</summary>
    [DataField]
    public float DazeStamina;

    /// <summary>When it can plug in again after being thrown out of a helm.</summary>
    [ViewVariables]
    public TimeSpan NextPlug;
}

/// <summary>Someone plugged into a ship's helm. Their body stays in the chair; what they see and work is the ship's.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGHelmLinkComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public EntityUid Helm;

    /// <summary>What they look through and move about.</summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid Eye;

    [ViewVariables]
    public EntityUid? Action;

    /// <summary>Whether the body's own sight stops at walls, put back afterwards.</summary>
    [ViewVariables]
    public bool DrawFov = true;

    /// <summary>When they are next told that their body is being hit.</summary>
    [ViewVariables]
    public TimeSpan NextHurt;
}

/// <summary>Come back from the ship into the body.</summary>
public sealed partial class WGHelmUnplugActionEvent : InstantActionEvent;

[Serializable, NetSerializable]
public sealed partial class WGHelmPlugDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class WGHelmUnplugDoAfterEvent : SimpleDoAfterEvent;
