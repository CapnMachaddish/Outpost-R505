using Content.Shared._WG.TidyMagnet;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.TidyMagnet;

/// <summary>
/// A magnet that picks loose items off the floor in its area and brings them to a target: a rack or table, a disposal
/// unit, a crate or other storage, or a spot on the floor. With <see cref="WGHullTidyMagnetComponent"/> it clears the
/// outside of its ship instead.
/// </summary>
[RegisterComponent]
public sealed partial class WGTidyMagnetComponent : Component
{
    [DataField] public WGTidyMagnetSettings Settings = new();

    /// <summary>
    /// Only an active admin with the Spawn or Mapping flag may open its window or change anything about it. No access list,
    /// ID, emag, AI or cyborg gets round this.
    /// </summary>
    [DataField] public bool StaffOnly;

    /// <summary>The linked rack, table, disposal unit or storage.</summary>
    [DataField] public EntityUid? Target;

    /// <summary>The linked floor tile, used while <see cref="Target"/> is empty.</summary>
    [DataField] public Vector2i? TargetTile;

    /// <summary>The linked target went away. The magnet stops until it is linked again.</summary>
    [DataField] public bool TargetLost;

    /// <summary>The linked disposal unit a full pile overflows into. Without one, the nearest to the pile is used.</summary>
    [DataField] public EntityUid? OverflowUnit;

    /// <summary>What the machine does with which items.</summary>
    [DataField] public ProtoId<WGTidyMagnetRulesPrototype> Rules = "WGTidyMagnetRules";

    /// <summary>Items the machine never takes, on top of the ones its rules and every tidy magnet leave.</summary>
    [DataField] public EntityWhitelist? Blacklist;

    /// <summary>The furthest its area may be set to reach, in metres.</summary>
    [DataField] public float MaxReach = 12f;

    /// <summary>The furthest its target may stand from it, in metres.</summary>
    [DataField] public float TargetRange = 16f;

    /// <summary>How often it looks over its area.</summary>
    [DataField] public TimeSpan ScanInterval = TimeSpan.FromSeconds(5);

    /// <summary>Items it moves at once.</summary>
    [DataField] public int MaxPulls = 3;

    /// <summary>Seconds an item is held before it flies, plus <see cref="PullTimePerMetre"/> for each metre out.</summary>
    [DataField] public float PullTimeBase = 0.8f;
    [DataField] public float PullTimePerMetre = 0.03f;

    /// <summary>People this close to an item, in metres, start its lying time again.</summary>
    [DataField] public float PeopleRange = 2f;

    /// <summary>The sound of the laser. Swap the path to change it.</summary>
    [DataField] public SoundSpecifier? LaserSound;

    /// <summary>The least time between two shots of one machine, and so between two of its sounds.</summary>
    [DataField] public TimeSpan LaserInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>The two beams' sprites: at the machine, along the way and at the item.</summary>
    [DataField] public SpriteSpecifier? LaserMuzzle;
    [DataField] public SpriteSpecifier? LaserBeam;
    [DataField] public SpriteSpecifier? LaserHit;

    /// <summary>How far each beam runs from the line between the machine and the item, in metres.</summary>
    [DataField] public float LaserSpread = 0.09f;

    /// <summary>The puff left over the item for a moment. Clients spawn it themselves.</summary>
    [DataField] public EntProtoId? LaserPuff;

    [DataField] public float IdleLoad = 200f;
    [DataField] public float WorkingLoad = 4000f;

    /// <summary>An admin placed it in this round. Not saved, so one that comes with a map is no longer marked.</summary>
    public bool PlacedThisRound;

    /// <summary>The admin who just placed it and is asked for its drop-off when the window opens.</summary>
    public EntityUid? PickFor;

    public WGTidyMagnetStatus Status = WGTidyMagnetStatus.Off;
    public TimeSpan NextScan;
    public TimeSpan NextPickup;
    public uint ScanCount;

    public TimeSpan NextLaser;
    public TimeSpan BusyUntil;

    /// <summary>Why the last ready item couldn't be moved, while it is still waiting.</summary>
    public WGTidyMagnetStatus? Trouble;

    /// <summary>The nearest disposal unit, looked up rarely.</summary>
    public EntityUid? NearestUnit;
    public TimeSpan NextUnitSearch;

    /// <summary>What was moved or destroyed since the last admin log line, by prototype.</summary>
    public readonly Dictionary<(WGTidyDeed Deed, string Prototype), int> Tally = new();
    public TimeSpan TallyEnd;

    /// <summary>Items being held right now: when each is due, and what for.</summary>
    public readonly Dictionary<EntityUid, WGTidyHold> Pulling = new();

    /// <summary>Items that lay long enough at the last scan, nearest first.</summary>
    public readonly List<EntityUid> Ready = new();

    /// <summary>When each item in the area was first seen where it lies now.</summary>
    public readonly Dictionary<EntityUid, WGTidySeen> Seen = new();
}

/// <summary>What a magnet knows of an item it sees again and again, so that it is worked out once.</summary>
public sealed class WGTidySeen
{
    /// <summary>Where it lay when <see cref="Since"/> began.</summary>
    public System.Numerics.Vector2 Position;

    /// <summary>Since when it has lain there with nobody beside it.</summary>
    public TimeSpan Since;

    /// <summary>The scan that saw it last.</summary>
    public uint Scan;

    /// <summary>What the rules said about it, until it is touched or the settings change.</summary>
    public WGTidyVerdict? Verdict;

    /// <summary>The scan from which it is worth checking again whether a wall hides it.</summary>
    public uint LookAgain;
}

/// <summary>What the rules make of an item: what to do, whether a disposal unit may have it, and its worth in thalers.</summary>
public readonly record struct WGTidyVerdict(WGTidyAction Action, bool MayDispose, float Price);

/// <summary>What an item is held for.</summary>
public enum WGTidyPurpose : byte
{
    /// <summary>To bring it to the target.</summary>
    Target,
    /// <summary>To put it from the floor into the disposal unit.</summary>
    Dispose,
    /// <summary>To put it from the full pile into the disposal unit.</summary>
    Overflow,
}

public readonly record struct WGTidyHold(TimeSpan End, WGTidyPurpose Purpose);

public enum WGTidyDeed : byte
{
    Moved,
    Disposed,
    Lasered,
}

/// <summary>
/// The items on a tile that tidy magnets pile things on. Magnets that share the tile share this, so none of them counts
/// it again, and each knows at once what another set down.
/// </summary>
public sealed class WGTidyPile
{
    public readonly Dictionary<EntityUid, WGTidySeen> Items = new();

    /// <summary>When it was last looked over, and when a magnet last asked for it.</summary>
    public TimeSpan Refreshed = TimeSpan.MinValue;
    public TimeSpan Used;
    public uint Scan;
}

/// <summary>
/// Makes a tidy magnet clear the outside of its own ship: the hull's tiles that are open to space, and what drifts
/// within a few metres of them. Never the inside, another grid, or anything near a person outside.
/// </summary>
[RegisterComponent]
public sealed partial class WGHullTidyMagnetComponent : Component
{
    /// <summary>How far from the hull an item may drift, in metres.</summary>
    [DataField] public float HullMargin = 4f;

    /// <summary>Drifting items this close to another grid are left alone, in metres.</summary>
    [DataField] public float OtherGridRange = 6f;

    /// <summary>The ship counts as moving above these, in metres and radians per second.</summary>
    [DataField] public float MaxSpeed = 1.5f;
    [DataField] public float MaxSpin = 0.2f;

    /// <summary>A pass started by hand ends after this long, even if something is still waiting.</summary>
    [DataField] public TimeSpan PassLimit = TimeSpan.FromMinutes(5);

    /// <summary>How long a map of the ship's outside is used before it is drawn again.</summary>
    [DataField] public TimeSpan OutsideAge = TimeSpan.FromSeconds(30);

    /// <summary>When the pass started by hand ends; null when none is running.</summary>
    public TimeSpan? PassEnd;
    public TimeSpan LastMoved;
    public TimeSpan NextOutside;

    /// <summary>The ship <see cref="Outside"/> and <see cref="Inside"/> were drawn for.</summary>
    public EntityUid? MappedGrid;

    /// <summary>Tiles open to space, and the hull walls beside them.</summary>
    public readonly HashSet<Vector2i> Outside = new();

    /// <summary>Tiles seen enclosed at any time. They stay inside when the hull is breached.</summary>
    public readonly HashSet<Vector2i> Inside = new();
}

/// <summary>On a multitool used on a tidy magnet: what it is used on next becomes that magnet's target.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGTidyMagnetLinkComponent : Component
{
    public EntityUid Magnet;
    public TimeSpan Expires;

    /// <summary>Whether it links the disposal unit for the overflow, rather than the target.</summary>
    public bool Overflow;
}
