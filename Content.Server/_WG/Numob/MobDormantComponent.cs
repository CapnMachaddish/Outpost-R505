namespace Content.Server._WG.Numob;

/// <summary>
/// Keeps a mob idle until it sees a hostile, is hurt or hears a loud sound, and idle again once all is quiet.
/// </summary>
[RegisterComponent]
public sealed partial class MobDormantComponent : Component
{
    /// <summary>Time from seeing a hostile or being hurt to waking.</summary>
    [DataField]
    public TimeSpan WakeDelay = TimeSpan.FromSeconds(1);

    /// <summary>How loud a loud sound must be to wake the mob. 0 turns waking by sound off.</summary>
    [DataField]
    public float WakeLoudness = 1f;

    /// <summary>Quiet time before an awake mob goes home and sleeps again. 0 keeps it awake.</summary>
    [DataField]
    public TimeSpan ResetAfter = TimeSpan.FromSeconds(30);

    /// <summary>Distance from its leash home at which a mob counts as home.</summary>
    [DataField]
    public float HomeRange = 2f;

    /// <summary>The awake mob is walking back to its leash home to sleep.</summary>
    [ViewVariables]
    public bool Returning;

    /// <summary>The walk home failed, so the mob sleeps where it stands.</summary>
    [ViewVariables]
    public bool ReturnFailed;

    /// <summary>The mob has woken and acts normally.</summary>
    [ViewVariables]
    public bool Awake;

    /// <summary>When a waking mob wakes. Zero while nothing has woken it.</summary>
    [ViewVariables]
    public TimeSpan WakeAt;

    /// <summary>Start of the current quiet time while awake.</summary>
    [ViewVariables]
    public TimeSpan QuietSince;

    /// <summary>
    /// The sight the mob had asleep, put back when it sleeps again. Unset while awake sight is unchanged.
    /// </summary>
    [ViewVariables]
    public float? SleepVision;

    /// <summary>When the mob is next checked.</summary>
    [ViewVariables]
    public TimeSpan NextCheck;
}

/// <summary>Why a dormant mob started to wake, for the decision log.</summary>
public enum MobDormantWake : byte
{
    None,
    Seen,
    Hurt,
    Heard,
}
