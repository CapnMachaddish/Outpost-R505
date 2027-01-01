namespace Content.Server._WG.Numob;

/// <summary>
/// Decides when a mob that would retreat, regroup or flee stays to fight instead, and when one that pulled back
/// comes back.
/// </summary>
[RegisterComponent]
public sealed partial class MobPullBackComponent : Component
{
    /// <summary>Seconds between checks of a mob that is pulling back.</summary>
    [DataField]
    public float CheckInterval = 0.5f;

    /// <summary>A hostile this close that is fast enough keeps the mob from pulling back.</summary>
    [DataField]
    public float ContactRange = 2.5f;

    /// <summary>The share of the mob's own speed at which a hostile in contact range can't be outrun.</summary>
    [DataField]
    public float OutrunFactor = 0.9f;

    /// <summary>Seconds a mob fights for when it can't get away, before it may pull back again.</summary>
    [DataField]
    public float StandTime = 8f;

    /// <summary>Hits while pulling back, inside <see cref="HurtWindow"/>, that make the mob turn and fight.</summary>
    [DataField]
    public int HurtHits = 2;

    /// <summary>Seconds in which <see cref="HurtHits"/> must land.</summary>
    [DataField]
    public float HurtWindow = 6f;

    /// <summary>Seconds of pulling back after which the mob checks the ground it gained.</summary>
    [DataField]
    public float GainTime = 4f;

    /// <summary>Tiles farther from the threat the mob must be by then, or it turns and fights.</summary>
    [DataField]
    public float MinGain = 2f;

    /// <summary>An ally fighting in contact within this range brings the mob back.</summary>
    [DataField]
    public float HelpRange = 8f;

    /// <summary>The share of its health the mob needs to come back for an ally.</summary>
    [DataField]
    public float HelpHealth = 0.5f;

    /// <summary>This many more allies near the mob than when it pulled back bring it back.</summary>
    [DataField]
    public int Reinforced = 2;

    /// <summary>The share of its health at which the mob comes back by itself.</summary>
    [DataField]
    public float RecoverHealth = 0.6f;

    /// <summary>Seconds the mob stays away at least before it comes back recovered.</summary>
    [DataField]
    public float MinAway = 5f;

    /// <summary>Seconds a mob that came back can't pull back again.</summary>
    [DataField]
    public float ReturnHold = 10f;

    [ViewVariables]
    public TimeSpan NextCheck;

    /// <summary>The mob fights and does not pull back until this time.</summary>
    [ViewVariables]
    public TimeSpan StayUntil;

    /// <summary>Whether the mob was pulling back at the last check.</summary>
    [ViewVariables]
    public bool Pulling;

    /// <summary>When the pull back under way began.</summary>
    [ViewVariables]
    public TimeSpan PullStart;

    /// <summary>How far the threat was when the pull back began.</summary>
    [ViewVariables]
    public float StartDistance;

    /// <summary>Allies near the mob when the pull back began.</summary>
    [ViewVariables]
    public int StartAllies;

    /// <summary>Hits taken while pulling back that count towards turning round.</summary>
    [ViewVariables]
    public int Hits;

    /// <summary>When the first counted hit landed.</summary>
    [ViewVariables]
    public TimeSpan HitsAt;
}

/// <summary>Why a mob stayed in or came back to a fight. The number is the score of its decision.</summary>
public enum MobPullBackReason : byte
{
    None,

    /// <summary>A hostile in contact range is as fast as the mob.</summary>
    Contact,

    /// <summary>No safe place could be reached.</summary>
    NoRoute,

    /// <summary>The mob kept being hit while it pulled back.</summary>
    Hurt,

    /// <summary>The mob did not get farther from the threat.</summary>
    NoGain,

    /// <summary>The squad has nobody to cover a retreat.</summary>
    NoCover,

    /// <summary>No hostile is left.</summary>
    Clear,

    /// <summary>An ally is still fighting close by.</summary>
    Help,

    /// <summary>More allies arrived.</summary>
    Reinforced,

    /// <summary>The mob recovered.</summary>
    Recovered,
}
