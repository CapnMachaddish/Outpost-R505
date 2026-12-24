using System.Numerics;

namespace Content.Shared.Construction.Prototypes;

public sealed partial class ConstructionPrototype
{
    /// <summary>
    /// How far the blueprint is drawn from its tile, for a structure whose own sprite is offset as far, such as a wall
    /// light drawn on the wall behind it. The client can't read the offset off the structure: graph nodes hide it.
    /// </summary>
    [DataField]
    public Vector2 GhostOffset;
}