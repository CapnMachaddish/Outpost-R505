using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.TidyMagnet;

/// <summary>Kinds of item a tidy magnet can be told to take. An item can be several; it is taken only if all of them are on.</summary>
[Flags]
public enum WGTidyKinds
{
    None = 0,
    Clothing = 1 << 0,
    Trash = 1 << 1,
    Tools = 1 << 2,
    Weapons = 1 << 3,
    Food = 1 << 4,
    Papers = 1 << 5,
    Materials = 1 << 6,
    Other = 1 << 7,
    All = Clothing | Trash | Tools | Weapons | Food | Papers | Materials | Other,
}

/// <summary>What a tidy magnet can be set to in its window. Saved with the map or ship it stands on.</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class WGTidyMagnetSettings
{
    /// <summary>Clears its area by itself. A ship's magnet does so only while the ship stands still.</summary>
    [DataField] public bool Enabled = true;

    /// <summary>Radius of the area in metres, from the machine.</summary>
    [DataField] public float Reach = 6f;

    /// <summary>Uses the marked rectangle instead of the circle.</summary>
    [DataField] public bool Rectangle;

    /// <summary>Sides of the rectangle, in tiles out from the machine's own tile along the grid.</summary>
    [DataField] public int West = 4;
    [DataField] public int East = 4;
    [DataField] public int South = 4;
    [DataField] public int North = 4;

    /// <summary>Takes items it has no line of sight to.</summary>
    [DataField] public bool ThroughWalls;

    /// <summary>Seconds an item has to lie untouched, with nobody beside it, before it is taken.</summary>
    [DataField] public int LyingSeconds = 60;

    [DataField] public WGTidyKinds Kinds = WGTidyKinds.All;

    /// <summary>Seconds between one pickup and the next.</summary>
    [DataField] public float Wait = 2f;

    /// <summary>Items on the target's tile at which a rack, table or floor spot counts as full.</summary>
    [DataField] public int PileLimit = MaxPile;

    /// <summary>Destroys what the rules call real trash where it lies, instead of piling it up.</summary>
    [DataField] public bool LaserTrash = true;

    /// <summary>Sends the least valuable item of a full pile to a disposal unit, so the next one has room.</summary>
    [DataField] public bool Overflow = true;

    /// <summary>Seconds a ship has to stand still before its magnet starts by itself.</summary>
    [DataField] public int StillSeconds = 60;

    /// <summary>The largest pile a magnet can be set to.</summary>
    public const int MaxPile = 200;

    public WGTidyMagnetSettings Clone()
    {
        return (WGTidyMagnetSettings) MemberwiseClone();
    }

    /// <summary>The values in one line, for the admin log.</summary>
    public string Describe()
    {
        var area = Rectangle ? $"rectangle N{North} S{South} W{West} E{East}" : $"circle {Reach} m";
        return $"{(Enabled ? "on" : "off")}, {area}, through walls {ThroughWalls}, lying {LyingSeconds} s, wait {Wait} s, " +
               $"still {StillSeconds} s, pile {PileLimit}, overflow {Overflow}, laser {LaserTrash}, kinds {Kinds}";
    }

    /// <summary>A copy with every value held to what the machine allows, or null if a number isn't one.</summary>
    public WGTidyMagnetSettings? Clamped(float maxReach)
    {
        if (!float.IsFinite(Reach) || !float.IsFinite(Wait))
            return null;

        var side = (int) maxReach;
        var copy = Clone();
        copy.Reach = Math.Clamp(Reach, 1f, maxReach);
        copy.West = Math.Clamp(West, 0, side);
        copy.East = Math.Clamp(East, 0, side);
        copy.South = Math.Clamp(South, 0, side);
        copy.North = Math.Clamp(North, 0, side);
        copy.LyingSeconds = Math.Clamp(LyingSeconds, 10, 600);
        copy.Kinds = Kinds & WGTidyKinds.All;
        copy.Wait = Math.Clamp(Wait, 1f, 60f);
        copy.PileLimit = Math.Clamp(PileLimit, 1, MaxPile);
        copy.StillSeconds = Math.Clamp(StillSeconds, 10, 600);
        return copy;
    }
}

/// <summary>What a tidy magnet is doing, or why it isn't.</summary>
[Serializable, NetSerializable]
public enum WGTidyMagnetStatus : byte
{
    Off,
    NoPower,
    /// <summary>A ship's magnet that only starts by hand.</summary>
    Ready,
    Idle,
    Working,
    /// <summary>The target has no room left.</summary>
    TargetFull,
    /// <summary>The linked target was taken away or destroyed, or the spot can't hold anything.</summary>
    TargetGone,
    TargetLocked,
    /// <summary>The ship is moving, or was until a moment ago.</summary>
    ShipMoving,
    /// <summary>The ship is on a planet, where nothing outside it is adrift.</summary>
    NotInSpace,
    /// <summary>The pile is full, and nothing on it may go down a disposal unit.</summary>
    PileKept,
    /// <summary>The pile is full, and there is no disposal unit with room for the overflow.</summary>
    NoDisposal,
    /// <summary>The pile is full, and somebody stands beside it.</summary>
    PileWatched,
}

/// <summary>Fluent keys that follow from a magnet's state.</summary>
public static class WGTidyMagnetText
{
    /// <summary>The key of the line that says what a magnet is doing.</summary>
    public static string Status(WGTidyMagnetStatus status)
    {
        return "wg-tidy-magnet-status-" + status.ToString().ToLowerInvariant();
    }

    /// <summary>The key of the name of a kind of item.</summary>
    public static string Kind(WGTidyKinds kind)
    {
        return "wg-tidy-magnet-kind-" + kind.ToString().ToLowerInvariant();
    }
}

[Serializable, NetSerializable]
public enum WGTidyMagnetVisuals : byte
{
    State,
}

/// <summary>The sprite's states.</summary>
[Serializable, NetSerializable]
public enum WGTidyMagnetLook : byte
{
    Off,
    Idle,
    Working,
    Full,
}

[Serializable, NetSerializable]
public enum WGTidyMagnetLayers : byte
{
    Base,
    Screen,
}

[Serializable, NetSerializable]
public enum WGTidyMagnetUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class WGTidyMagnetState(
    WGTidyMagnetSettings settings,
    WGTidyMagnetStatus status,
    string? target,
    Vector2? targetSpot,
    float maxReach,
    bool hull,
    bool pass,
    string? overflow,
    bool overflowLinked,
    bool serverSet,
    Vector2? overflowSpot,
    float targetRange,
    bool staffOnly,
    bool placedThisRound,
    NetEntity? pickFor) : BoundUserInterfaceState
{
    public readonly WGTidyMagnetSettings Settings = settings;
    public readonly WGTidyMagnetStatus Status = status;

    /// <summary>Name of the linked target; null for a floor spot.</summary>
    public readonly string? Target = target;

    /// <summary>Where the target is, in the grid's coordinates; null if it is gone.</summary>
    public readonly Vector2? TargetSpot = targetSpot;

    public readonly float MaxReach = maxReach;

    /// <summary>Whether this is the ship version, which clears the outside of its ship.</summary>
    public readonly bool Hull = hull;

    /// <summary>Whether a pass started by hand is running.</summary>
    public readonly bool Pass = pass;

    /// <summary>Name of the disposal unit a full pile overflows into; null while there is none.</summary>
    public readonly string? Overflow = overflow;

    /// <summary>Whether that unit was linked, rather than being the nearest.</summary>
    public readonly bool OverflowLinked = overflowLinked;

    /// <summary>Whether the server's own values stand in for some of these settings.</summary>
    public readonly bool ServerSet = serverSet;

    /// <summary>Where the disposal unit is, in the grid's coordinates; null while there is none.</summary>
    public readonly Vector2? OverflowSpot = overflowSpot;

    /// <summary>The furthest the target and the disposal unit may stand from the machine, in metres.</summary>
    public readonly float TargetRange = targetRange;

    /// <summary>Whether this is a station's magnet, which staff point at things in the world.</summary>
    public readonly bool StaffOnly = staffOnly;

    /// <summary>Whether an admin placed it in this round, so it is gone with the round.</summary>
    public readonly bool PlacedThisRound = placedThisRound;

    /// <summary>The admin who just placed it, and picks its drop-off next.</summary>
    public readonly NetEntity? PickFor = pickFor;
}

/// <summary>
/// Staff clicked the drop-off, or with <paramref name="overflow"/> the disposal unit, in the world: a thing, or the floor
/// at that spot if there is none.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGTidyMagnetPickMessage(bool overflow, NetEntity? target, NetCoordinates spot) : BoundUserInterfaceMessage
{
    public readonly bool Overflow = overflow;
    public readonly NetEntity? Target = target;
    public readonly NetCoordinates Spot = spot;
}

/// <summary>Asks to replace the magnet's settings.</summary>
[Serializable, NetSerializable]
public sealed class WGTidyMagnetSettingsMessage(WGTidyMagnetSettings settings) : BoundUserInterfaceMessage
{
    public readonly WGTidyMagnetSettings Settings = settings;
}

/// <summary>Asks a ship's magnet to start one pass, or to stop the one running.</summary>
[Serializable, NetSerializable]
public sealed class WGTidyMagnetPassMessage(bool start) : BoundUserInterfaceMessage
{
    public readonly bool Start = start;
}

/// <summary>
/// Asks to drop the linked target and use the floor in front of the machine, or to drop the linked overflow and use the
/// nearest disposal unit.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGTidyMagnetClearTargetMessage(bool overflow) : BoundUserInterfaceMessage
{
    public readonly bool Overflow = overflow;
}
