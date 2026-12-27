using Content.Shared._WG.DockingTube;

namespace Content.Client._WG.DockingTube;

/// <summary>How a docking tube's piece is drawn at present.</summary>
[RegisterComponent]
public sealed partial class WGDockingTubeDrawnComponent : Component
{
    /// <summary>The style its layers were put down for.</summary>
    public WGDockingTubePieceStyle? Piece;

    /// <summary>Layers put down for it.</summary>
    public int Count;

    /// <summary>Which of them is the entity's own door layer, or -1.</summary>
    public int Door = -1;

    public Color Color;

    /// <summary>The light that shines now.</summary>
    public WGDockingTubeLight? Light;
}
