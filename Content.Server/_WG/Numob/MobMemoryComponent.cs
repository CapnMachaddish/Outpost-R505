namespace Content.Server._WG.Numob;

/// <summary>Makes the mob share its group's memory of hostiles and act on the group's alert phase.</summary>
[RegisterComponent]
public sealed partial class MobMemoryComponent : Component
{
    /// <summary>How long the group stays wary after something was seen or heard and not found.</summary>
    [DataField]
    public TimeSpan WaryTime = TimeSpan.FromMinutes(5);

    /// <summary>How long after its last fight the group stays hunted, however often it loses a hostile since.</summary>
    [DataField]
    public TimeSpan HuntedTime = TimeSpan.FromMinutes(3);

    /// <summary>Scales the time to notice a hostile while the group is wary.</summary>
    [DataField]
    public float WaryNotice = 0.7f;

    /// <summary>Scales the time to notice a hostile while the group is hunted.</summary>
    [DataField]
    public float HuntedNotice = 0.5f;

    /// <summary>The phase from which the mob stops sitting, resting and following its routine.</summary>
    [DataField]
    public MobAlertPhase RestlessFrom = MobAlertPhase.Hunted;

    /// <summary>The routine activity a restless mob does.</summary>
    [DataField]
    public MobRoutineActivity RestlessActivity = MobRoutineActivity.Patrol;

    /// <summary>How much more a patrol favours an area near the last contact while the group is not calm.</summary>
    [DataField]
    public float PatrolBias = 2f;

    /// <summary>How near the last contact a patrol area counts as near it.</summary>
    [DataField]
    public float PatrolBiasRange = 10f;

    /// <summary>Scales the length of a search started while the group is hunted.</summary>
    [DataField]
    public float SearchScale = 1.5f;

    /// <summary>
    /// How near a hunted group's last contact a search has to start to begin from the contact. 0 turns it off.
    /// </summary>
    [DataField]
    public float SearchMemoryRange = 12f;

    /// <summary>How old the last contact may be for a search to begin from it.</summary>
    [DataField]
    public TimeSpan SearchMemoryAge = TimeSpan.FromSeconds(90);

    /// <summary>Whether a remembered hostile seen again is called out at once.</summary>
    [DataField]
    public bool KnowsAgain = true;

    /// <summary>How long a hostile has to be out of the group's sight to count as seen again.</summary>
    [DataField]
    public TimeSpan AgainGap = TimeSpan.FromSeconds(30);

    /// <summary>How long the group remembers a hostile it no longer sees.</summary>
    [DataField]
    public TimeSpan HostileMemory = TimeSpan.FromMinutes(30);

    [ViewVariables]
    public MobAlertPhase Phase;

    [ViewVariables]
    public TimeSpan PhaseUntil;

    [ViewVariables]
    public TimeSpan NextCheck;

    [ViewVariables]
    public TimeSpan NextTouch;
}

/// <summary>How alert a group is between fights.</summary>
public enum MobAlertPhase : byte
{
    Calm,

    /// <summary>Something was seen or heard and not found.</summary>
    Wary,

    /// <summary>A hostile the group fought got away.</summary>
    Hunted,
}
