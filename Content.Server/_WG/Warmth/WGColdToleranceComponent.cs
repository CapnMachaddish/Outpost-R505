using Content.Shared._NF.Cloning;

namespace Content.Server._WG.Warmth;

/// <summary>The Temperature Tolerance trait: the body loses heat to the cold more slowly, on top of its fur and clothes.</summary>
[RegisterComponent]
public sealed partial class WGColdToleranceComponent : Component, ITransferredByCloning
{
    /// <summary>The share of the heat it would lose that it still loses.</summary>
    [DataField]
    public float CoolingCoefficient = 0.6f;
}
