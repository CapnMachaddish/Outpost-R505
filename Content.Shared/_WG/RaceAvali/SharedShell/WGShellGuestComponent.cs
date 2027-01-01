using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceAvali.SharedShell;

/// <summary>Someone inside an Avali's nanite shell. They can't act, but walking or a click on the alert lets them out.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGShellGuestComponent : Component
{
    /// <summary>The Avali whose shell it is. Known to the server only.</summary>
    [ViewVariables]
    public EntityUid Host;

    /// <summary>From when a step lets them out, so that a key still held as the shell closes doesn't.</summary>
    [ViewVariables]
    public TimeSpan StepsOutFrom;
}

/// <summary>Raised on a guest that clicks its alert to leave the shell.</summary>
public sealed partial class WGLeaveShellAlertEvent : BaseAlertEvent;

/// <summary>Raised on a shell's Avali when someone has reached in for the guest long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPullFromShellDoAfterEvent : SimpleDoAfterEvent;
