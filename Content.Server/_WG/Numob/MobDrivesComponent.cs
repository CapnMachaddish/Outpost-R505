namespace Content.Server._WG.Numob;

/// <summary>
/// How a mob weighs the jobs it could do (<see cref="MobJobSystem"/>): what it prefers, how far it will walk for one and
/// how much better another has to be before it drops the one it is on. Categories still come first: a preference
/// never puts routine work ahead of an emergency.
/// </summary>
[RegisterComponent]
public sealed partial class MobDrivesComponent : Component
{
    /// <summary>Weight by job name, 1 when not listed. Above 1 the mob takes the job sooner, below 1 later.</summary>
    [DataField]
    public Dictionary<string, float> Drives = new();

    /// <summary>How many times better another job of the same category has to score to replace the running one.</summary>
    [DataField]
    public float SwitchMargin = 1.25f;

    /// <summary>The walk, in tiles, that halves a job's score. Zero leaves distance out.</summary>
    [DataField]
    public float CostScale;

    /// <summary>How much each recent failure at a job takes off the mob's confidence in it.</summary>
    [DataField]
    public float FailureWeight = 0.25f;

    /// <summary>How long a failure at a job is remembered.</summary>
    [DataField]
    public TimeSpan FailureMemory = TimeSpan.FromMinutes(2);
}
