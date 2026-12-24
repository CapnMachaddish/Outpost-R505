namespace Content.Server._WG.DockingTube;

/// <summary>A piece of an extended docking tube: a section of its walls, or its docking port.</summary>
[RegisterComponent]
public sealed partial class WGDockingTubePartComponent : Component
{
    /// <summary>The housing it belongs to.</summary>
    [ViewVariables]
    public EntityUid? Tube;
}
