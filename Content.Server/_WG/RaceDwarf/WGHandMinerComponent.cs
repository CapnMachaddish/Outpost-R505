namespace Content.Server._WG.RaceDwarf;

/// <summary>A body that gets more ore out of each vein it breaks with a tool in its own hand.</summary>
[RegisterComponent]
public sealed partial class WGHandMinerComponent : Component
{
    /// <summary>The extra ore, as a share of what the vein gives.</summary>
    [DataField]
    public float ExtraShare = 0.25f;

    /// <summary>No extra ore this close to an anomaly, since some of them grow new veins.</summary>
    [DataField]
    public float AnomalyRange = 15f;
}
