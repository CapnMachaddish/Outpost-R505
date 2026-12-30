namespace Content.Server._WG.Numob;

/// <summary>
/// Gives a calm mob a routine: a cycle of activities it repeats. Each mob starts at a random point of the cycle, so
/// a group is spread over the activities at any time.
/// </summary>
[RegisterComponent]
public sealed partial class MobRoutineComponent : Component
{
    /// <summary>The activities in order, each with how long it lasts.</summary>
    [DataField(required: true)]
    public List<MobRoutineStep> Cycle = new();

    /// <summary>Where in the cycle this mob started. Null until first asked.</summary>
    [ViewVariables]
    public TimeSpan? Offset;
}

/// <summary>One activity of a routine.</summary>
[DataDefinition]
public sealed partial class MobRoutineStep
{
    /// <summary>What the mob does.</summary>
    [DataField(required: true)]
    public MobRoutineActivity Activity;

    /// <summary>How long it lasts, in minutes.</summary>
    [DataField]
    public float Minutes = 5f;
}

/// <summary>What a calm mob with a routine does.</summary>
public enum MobRoutineActivity : byte
{
    /// <summary>Uses idle spots to stand by or sit on.</summary>
    Spots,

    /// <summary>Walks the grid's patrol areas.</summary>
    Patrol,

    /// <summary>Rests in a bed.</summary>
    Rest,

    /// <summary>Wanders.</summary>
    Wander,
}
