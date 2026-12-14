namespace Content.Shared._WG.TrenchWar;

/// <summary>
/// On a planet's ground layer: the server lays trenches before the ground forms and runs the war over them.
/// </summary>
[RegisterComponent]
public sealed partial class WGTrenchWorldComponent : Component
{
    /// <summary>A fixed seed, so the same trenches come every round; null rolls one.</summary>
    [DataField]
    public int? Seed;
}
