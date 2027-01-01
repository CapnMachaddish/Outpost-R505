using Content.Shared._WG.CharacterSize;
using Content.Shared.Body.Part;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.BodyRig;

/// <summary>Fitted measurements and equipment restrictions for a scaled or custom body.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BodyRigShapeComponent : Component
{
    /// <summary>The slots it has nothing to wear anything in on.</summary>
    [DataField, AutoNetworkedField]
    public SlotFlags Closed;

    /// <summary>Measurements shared by movement, metabolism and equipment systems.</summary>
    [ViewVariables, AutoNetworkedField]
    public CharacterSizeMetrics Metrics = CharacterSizeMetrics.Standard;

    /// <summary><see cref="Metrics"/> as a map file holds it. Without it a body that is loaded would be fitted twice.</summary>
    [DataField]
    private float[] SavedMetrics
    {
        get => new[] { Metrics.Area, Metrics.Bulk, Metrics.Width, Metrics.Height, Metrics.Density };
        set => Metrics = value.Length == 5 ? new CharacterSizeMetrics(value[0], value[1], value[2], value[3], value[4]) : CharacterSizeMetrics.Standard;
    }

    /// <summary>Threshold before fitting, so later flat bonuses stay independent of body size.</summary>
    [DataField]
    public float? BaseStamina;

    /// <summary>Trauma threshold, blood volume and limb toughness multiplier from a wider target than the species'.</summary>
    [DataField]
    public float Toughness = 1f;

    /// <summary>Blood volume before fitting.</summary>
    [DataField]
    public FixedPoint2? BaseBlood;

    /// <summary>Last hunger and thirst band the movement speed was refreshed for.</summary>
    public int AppetiteBand;

    /// <summary>What the radius of its species' fixture was multiplied by; never more than 1, so it fits through doors.</summary>
    [DataField]
    public float Girth = 1f;

    /// <summary>What the density of its species' fixture was multiplied by.</summary>
    [DataField]
    public float Heft = 1f;
}

/// <summary>A part of a custom body, and what protects it by what it is drawn in.</summary>
[RegisterComponent]
public sealed partial class BodyRigWearsComponent : Component
{
    /// <summary>For each warped slot, the human parts armour must be made for, as <see cref="BodyRigSize.Protects(BodyRigPart, int)"/> has it.</summary>
    [ViewVariables]
    public BodyPartType[]?[] Armor = Array.Empty<BodyPartType[]?>();
}
