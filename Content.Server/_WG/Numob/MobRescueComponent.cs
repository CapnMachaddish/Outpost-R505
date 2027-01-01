using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>Makes a mob pull allies that are down or dead off dangerous ground and to a bed that heals.</summary>
[RegisterComponent]
public sealed partial class MobRescueComponent : Component
{
    /// <summary>How far the mob looks for an ally to move.</summary>
    [DataField]
    public float SearchRange = 15f;

    /// <summary>How close the mob stands to take hold of the ally.</summary>
    [DataField]
    public float GrabRange = 1.5f;

    /// <summary>How close to the bed the mob brings the ally before it lays them on it.</summary>
    [DataField]
    public float BedRange = 1.5f;

    /// <summary>How close to a spot on the floor the mob walks before it lets go.</summary>
    [DataField]
    public float SpotRange = 0.5f;

    /// <summary>Whether the mob takes the ally to a free bed that heals, medical beds first.</summary>
    [DataField]
    public bool UsesBeds = true;

    /// <summary>
    /// How far round a medical bed counts as its room: with no bed free the ally is laid on the floor there, and one
    /// already lying there is left.
    /// </summary>
    [DataField]
    public int RoomRange = 2;

    /// <summary>How far round the ally the mob looks for safe floor when there is no bed to take them to.</summary>
    [DataField]
    public int SafeRange = 8;

    /// <summary>How long ground hit from off the grid must have gone without a hit before the mob goes in for an ally.</summary>
    [DataField]
    public TimeSpan BraveAfter = TimeSpan.FromSeconds(6);

    /// <summary>Time between two looks for an ally to move.</summary>
    [DataField]
    public TimeSpan CheckInterval = TimeSpan.FromSeconds(1);

    /// <summary>How long an ally the mob could not move, or has moved, is left where it lies.</summary>
    [DataField]
    public TimeSpan LeaveTime = TimeSpan.FromSeconds(30);

    /// <summary>Tries at a grab something blocks before the mob, and everyone else, leaves the body a while.</summary>
    [DataField]
    public int MaxMisses = 3;

    [ViewVariables]
    public int Misses;

    /// <summary>The ally being moved.</summary>
    [ViewVariables]
    public EntityUid? Body;

    /// <summary>The bed the ally goes to, if any.</summary>
    [ViewVariables]
    public EntityUid? Bed;

    /// <summary>The floor the ally goes to with no bed.</summary>
    [ViewVariables]
    public EntityCoordinates? Spot;

    /// <summary>Counts the allies taken on, so a plan made for an earlier one is dropped.</summary>
    [ViewVariables]
    public int Revision;

    [ViewVariables]
    public TimeSpan NextCheck;
}
