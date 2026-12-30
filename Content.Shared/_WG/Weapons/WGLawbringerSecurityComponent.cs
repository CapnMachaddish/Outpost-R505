using Content.Shared._NF.Cloning;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Weapons;

/// <summary>Biometric authorization inherited by clones.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGLawbringerBiometricsComponent : Component, ITransferredByCloning
{
    /// <summary>Prediction hint for the current occupant. The server checks the live job on each use.</summary>
    [DataField, AutoNetworkedField]
    public bool CanPredict;
}

/// <summary>Lawbringer biometric lock.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGLawbringerSecurityComponent : Component
{
    /// <summary>Next permitted shock time.</summary>
    public TimeSpan NextShock;

    /// <summary>Unauthorized use announcement.</summary>
    [DataField]
    public SoundSpecifier Warning = new SoundPathSpecifier("/Audio/_WG/Weapons/Guns/Lawbringer/Intruder.wav");
}
