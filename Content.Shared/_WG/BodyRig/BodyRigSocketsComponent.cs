using Content.Shared.Body.Part;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.BodyRig;

/// <summary>A body part of a custom body: where limbs it has lost go back on it, and whether it can come off.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BodyRigSocketsComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public List<BodyRigSocket> Open = new();

    /// <summary>Whether the torso or head is drawn on it, so that it stays.</summary>
    [ViewVariables, AutoNetworkedField]
    public bool Core;
}

/// <summary>The slot of a lost limb, what limb goes in it, and what its body calls the one that was there.</summary>
[Serializable, NetSerializable]
public readonly record struct BodyRigSocket(string Slot, BodyPartType Type, BodyPartSymmetry Side, string Name)
{
    public bool Takes(BodyPartComponent limb)
    {
        return limb.PartType == Type && limb.Symmetry == Side;
    }
}
