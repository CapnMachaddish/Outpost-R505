namespace Content.Server._WG.Activity;

/// <summary>How hard a body is working, sampled once a second by <see cref="WGActivitySystem"/>.</summary>
[RegisterComponent, Access(typeof(WGActivitySystem))]
public sealed partial class WGActivityComponent : Component
{
    /// <summary>Smoothed activity: 0 at complete rest, 1 at sustained sprinting or fighting.</summary>
    [ViewVariables]
    public float Level;

    /// <summary>The last sample, bursts included, before smoothing.</summary>
    [ViewVariables]
    public float Instant;

    /// <summary>Bursts gathered since the last sample, added to the next one.</summary>
    [ViewVariables]
    public float Pending;

    /// <summary>Sample while dead, critical, asleep, buckled or lying down.</summary>
    [DataField]
    public float RestSample;

    /// <summary>Sample while standing with no direction held.</summary>
    [DataField]
    public float StillSample = 0.1f;

    /// <summary>Sample while walking.</summary>
    [DataField]
    public float WalkSample = 0.4f;

    /// <summary>Sample while sprinting.</summary>
    [DataField]
    public float SprintSample = 1f;

    /// <summary>Share of the walk or sprint sample kept without gravity.</summary>
    [DataField]
    public float WeightlessFactor = 0.5f;

    /// <summary>Added to the sample each second a do-after runs.</summary>
    [DataField]
    public float DoAfterSample = 0.2f;

    /// <summary>Burst for a melee swing.</summary>
    [DataField]
    public float MeleePulse = 0.5f;

    /// <summary>Burst for a thrown object.</summary>
    [DataField]
    public float ThrowPulse = 0.5f;

    /// <summary>Time constant, in seconds, of the moving average behind <see cref="Level"/>.</summary>
    [DataField]
    public float SmoothSeconds = 20f;
}
