using Robust.Shared.GameStates;

namespace Content.Shared._WG.Xenonids.Vision;

/// <summary>Drawn over the field of view for a viewer with <see cref="WGXenoVisionComponent"/>.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class RMCNightVisionVisibleComponent : Component
{
    /// <summary>Render order, lowest first; higher numbers draw above lower ones.</summary>
    [DataField]
    public int Priority;

    /// <summary>Alpha the sprite is drawn with; null keeps its own.</summary>
    [DataField]
    public float? Transparency;
}
