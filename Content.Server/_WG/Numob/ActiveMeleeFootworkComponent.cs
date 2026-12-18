namespace Content.Server._WG.Numob;

/// <summary>Marks a melee mob whose steering circles its target between swings.</summary>
[RegisterComponent]
public sealed partial class ActiveMeleeFootworkComponent : Component
{
    /// <summary>Which way the mob circles, 1 or -1, or 0 while it holds its place opposite another attacker.</summary>
    [ViewVariables]
    public float Side = 1f;

    /// <summary>The side that takes it away from another attacker of its target, 0 to hold, null with none.</summary>
    [ViewVariables]
    public float? Flank;

    /// <summary>When it next looks for another attacker of its target.</summary>
    [ViewVariables]
    public TimeSpan NextFlank;

    /// <summary>
    /// Whether the footwork stopped the mob turning the way it walks, to give that back when it ends.
    /// </summary>
    [ViewVariables]
    public bool HeldFacing;

    /// <summary>When the mob next picks a side to circle.</summary>
    [ViewVariables]
    public TimeSpan NextFlip;

    /// <summary>The mob stands facing its target after a swing until this time.</summary>
    [ViewVariables]
    public TimeSpan HoldUntil;
}
