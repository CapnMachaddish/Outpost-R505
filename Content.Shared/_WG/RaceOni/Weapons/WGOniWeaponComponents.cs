using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceOni.Weapons;

/// <summary>Someone who can make and use Oni weapons in full. The recipes look for it too.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGOniArmsComponent : Component;

/// <summary>A weapon only an Oni can take in both hands, or work on.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGOniWeaponComponent : Component
{
    /// <summary>What anyone else reads when they try to use both hands.</summary>
    [DataField]
    public LocId Refusal = "wg-oni-weapon-heavy";

    /// <summary>Whether it stays out of bags, belts and boxes. A deposit box takes it.</summary>
    [DataField]
    public bool Unbaggable;
}

/// <summary>A bow that puts more into an arrow than the arrow has by itself.</summary>
[RegisterComponent]
public sealed partial class WGWarBowComponent : Component
{
    /// <summary>What it multiplies the arrow's damage by.</summary>
    [DataField]
    public float Damage = 1.6f;
}
