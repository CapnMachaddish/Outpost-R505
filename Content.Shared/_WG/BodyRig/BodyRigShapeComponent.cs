using Content.Shared.Body.Part;
using Content.Shared.Inventory;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.BodyRig;

/// <summary>What the shape of a custom body changes about its wearer: what it is hit in, weighs and can wear.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BodyRigShapeComponent : Component
{
    /// <summary>The slots it has nothing to wear anything in on.</summary>
    [ViewVariables, AutoNetworkedField]
    public SlotFlags Closed;

    /// <summary>Its size to a human's, in steps. What its wearer needs, carries and withstands goes by it.</summary>
    [ViewVariables, AutoNetworkedField]
    public float Size = 1f;

    /// <summary>What the radius of its species' fixture was multiplied by; never more than 1, so it fits through doors.</summary>
    [ViewVariables]
    public float Girth = 1f;

    /// <summary>What the density of its species' fixture was multiplied by.</summary>
    [ViewVariables]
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
