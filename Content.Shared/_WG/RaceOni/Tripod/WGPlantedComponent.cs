using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._WG.RaceOni.Tripod;

/// <summary>Someone with their feet planted, as a mount for a long gun.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGPlantedComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Spread = 1.5f;

    [DataField, AutoNetworkedField]
    public float FireArc = 60f;

    /// <summary>Degrees a second they turn.</summary>
    [DataField, AutoNetworkedField]
    public float TurnSpeed = 90f;

    /// <summary>When they are next told that they face the wrong way to fire.</summary>
    [ViewVariables]
    public TimeSpan NextHint;

    /// <summary>The friend whose gun rests on their shoulder.</summary>
    [ViewVariables]
    public EntityUid? Friend;

    /// <summary>Where they stand. Pushed off it, they lose their footing.</summary>
    [ViewVariables]
    public EntityCoordinates Spot;
}

/// <summary>Someone who rests their long gun on a planted friend's shoulder. They can't walk, and the gun kicks less.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGRestedGunComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Kick = 0.5f;

    /// <summary>Whose shoulder it is.</summary>
    [ViewVariables]
    public EntityUid Mount;
}

/// <summary>Someone who walks with a machine gun in both hands more easily than others.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGHeavyGunnerComponent : Component
{
    /// <summary>The share of a machine gun's usual slowdown they keep.</summary>
    [DataField]
    public float Slowdown = 0.5f;

    /// <summary>The prototypes a machine gun comes from.</summary>
    [DataField]
    public List<string> Guns = new() { "BaseWeaponLightMachineGun", "BaseWeaponHeavyMachineGun" };
}
