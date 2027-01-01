namespace Content.Shared._WG.SsdIndicator;

/// <summary>When the body's player last disconnected, for the SSD line on close examine (#1321).</summary>
[RegisterComponent]
public sealed partial class WGSsdSinceComponent : Component
{
    [DataField]
    public TimeSpan Since;
}
