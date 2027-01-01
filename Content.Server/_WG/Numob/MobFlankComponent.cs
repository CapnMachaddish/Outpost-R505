namespace Content.Server._WG.Numob;

/// <summary>Lets a mob flank the hostile and close in on it from cover to cover.</summary>
[RegisterComponent]
public sealed partial class MobFlankComponent : Component
{
    /// <summary>Tile radius searched for flank and approach points.</summary>
    [DataField]
    public int Radius = 10;

    // Angles are measured at the hostile, between the mob and the flank point, in degrees.

    /// <summary>Smallest angle a flank point may have.</summary>
    [DataField]
    public float MinAngle = 20f;

    /// <summary>Largest angle a flank point may have.</summary>
    [DataField]
    public float MaxAngle = 150f;

    /// <summary>Angle that scores best.</summary>
    [DataField]
    public float IdealAngle = 80f;

    /// <summary>Degrees off the ideal angle at which the angle score falls to nothing.</summary>
    [DataField]
    public float AngleFalloff = 60f;

    /// <summary>How much the angle score counts against the distance to the point.</summary>
    [DataField]
    public float AngleWeight = 0.1f;

    /// <summary>How much farther from the hostile than the mob a flank point may be.</summary>
    [DataField]
    public float MaxRetreat = 2f;

    /// <summary>Shortest wait in seconds between flanks.</summary>
    [DataField]
    public float CooldownMin = 6f;

    /// <summary>Longest wait in seconds between flanks.</summary>
    [DataField]
    public float CooldownMax = 10f;

    /// <summary>How much closer to the hostile than the mob an approach point must be.</summary>
    [DataField]
    public float ApproachGain = 2f;

    /// <summary>Closest to the hostile an approach point may be.</summary>
    [DataField]
    public float ApproachMinDistance = 1.5f;

    /// <summary>How long the mob skips approach searches after one finds no point.</summary>
    [DataField]
    public TimeSpan RushCommit = TimeSpan.FromSeconds(6);

    /// <summary>Earliest time of the mob's next flank, rolled after each one.</summary>
    [ViewVariables]
    public TimeSpan NextFlank;

    /// <summary>When the mob may next search for a flank point.</summary>
    [ViewVariables]
    public TimeSpan NextSearch;

    /// <summary>When the mob may next search for an approach point.</summary>
    [ViewVariables]
    public TimeSpan RushUntil;
}
