using Content.Shared._WG.BodyRig;
using Content.Shared._WG.GearMounts;

namespace Content.Server._WG.BodyRig;

/// <summary>A humanoid whose limbs were fitted to its custom body: which body part entity each part of the body is.</summary>
[RegisterComponent]
public sealed partial class BodyRigLimbsComponent : Component
{
    /// <summary>The body the limbs were fitted to. The rest is found again from it when a saved body is loaded.</summary>
    [DataField]
    public string Hash = "";

    /// <summary>The body itself, to fit the limbs to again when they were restored some other way.</summary>
    public BodyRigData? Body;

    /// <summary>The parts the torso and the head are drawn on, which are always drawn.</summary>
    [ViewVariables]
    public ulong Core;

    /// <summary>Those of them that can't be cut off; a limb still can, in a body saved before they were refused.</summary>
    [ViewVariables]
    public ulong Stays;

    /// <summary>The part of the body each body part entity stands for.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, int> Parts = new();

    /// <summary>The body part entity whose damage each part of the body shows, where it has one.</summary>
    [ViewVariables]
    public Dictionary<int, EntityUid> Shows = new();

    /// <summary>Where each limb is, or goes back if it was lost.</summary>
    [ViewVariables]
    public Dictionary<int, BodyRigPlace> Places = new();

    /// <summary>Whether the limbs are all in place, as opposed to coming and going to fit the body.</summary>
    [ViewVariables]
    public bool Fitted;

    /// <summary>Limbs given abilities their kind lacks, such as a tail that holds items.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, BodyRigGrant> Granted = new();

    /// <summary>Its gear mounts, each with the parts that must be present for it to be.</summary>
    [ViewVariables]
    public List<(WGGearMount Mount, ulong Chain)> Mounts = new();

    /// <summary>How its legs move it, which a limb that carries it in their place takes over.</summary>
    [ViewVariables]
    public (float Walk, float Sprint, float Acceleration)? Speed;

    [ViewVariables]
    public TimeSpan NextWoundUpdate;
}

/// <summary>A body part a custom body gave abilities its kind lacks, so it hears of itself being switched on and off.</summary>
[RegisterComponent]
public sealed partial class BodyRigGrantedPartComponent : Component;

/// <summary>The part of the body a limb hangs from, and where on it.</summary>
public readonly record struct BodyRigPlace(int On, BodyRigSocket Socket);

/// <summary>What a limb was given beyond its kind, and whether it has it now.</summary>
public sealed class BodyRigGrant(BodyRigAbility abilities, BodyRigSide side)
{
    public readonly BodyRigAbility Abilities = abilities;

    /// <summary>The side the hand it holds with is on.</summary>
    public readonly BodyRigSide Side = side;

    public bool Active;

    /// <summary>The hand it holds with while it has it.</summary>
    public string? Hand;
}
