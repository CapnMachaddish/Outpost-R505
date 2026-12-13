using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Moyo;

/// <summary>Appearance key of a Moyo organ: whether it sits in a living body.</summary>
[Serializable, NetSerializable]
public enum WGMoyoOrganVisuals : byte
{
    Alive,
}

/// <summary>Sprite layers of a Moyo organ that has living and inert art: the organ itself and its unshaded glow.</summary>
[Serializable, NetSerializable]
public enum WGMoyoOrganLayers : byte
{
    Base,
    Glow,
}

/// <summary>
/// An organ whose art shows whether it lives: alight inside a living body, inert the moment it leaves one or its owner
/// dies. WGMoyoOrganVisualsSystem keeps the appearance data current; the prototype's GenericVisualizer draws it.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGMoyoLivingOrganComponent : Component;
