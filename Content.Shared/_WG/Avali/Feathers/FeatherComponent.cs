using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Avali.Feathers;

/// <summary>Marks an entity as an Avali feather.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class FeatherComponent : Component
{
    /// <summary>The donor's colour. Kept here because appearance data isn't saved, and a feather can be stored between shifts.</summary>
    [DataField]
    public Color? Color;

    /// <summary>The colour of the blood on it, or null for a clean one.</summary>
    [DataField]
    public Color? Blood;
}

/// <summary>Appearance data used to tint feather sprites.</summary>
[Serializable, NetSerializable]
public enum FeatherVisuals : byte
{
    FeatherColor,
    BloodColor,
}

/// <summary>Sprite layers used by feather entities.</summary>
[Serializable, NetSerializable]
public enum FeatherVisualLayers : byte
{
    Feather,
    Blood,
}
