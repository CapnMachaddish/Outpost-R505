namespace Content.Server._WG.Numob;

/// <summary>Makes the mob back off from a hostile that comes too close, or stand and fire when very close.</summary>
[RegisterComponent]
public sealed partial class MobKeepDistanceComponent : Component
{
    /// <summary>The distance the mob backs off to, scaled by gun class when it has engage ranges.</summary>
    [DataField]
    public float Distance = 3f;

    /// <summary>Within this distance a mob with a loaded gun stands and fires. 0 turns it off.</summary>
    [DataField]
    public float StandDistance = 1.5f;

    /// <summary>Seconds the hostile stays past the stand distance before the mob stops standing to fire.</summary>
    [DataField]
    public float StandLeave = 1f;

    /// <summary>When the hostile moved past the stand distance. Zero while it is within.</summary>
    [ViewVariables]
    public TimeSpan StandFarSince;
}
