using Robust.Shared.Audio;
using Robust.Shared.Map;

namespace Content.Server._WG.Pyramid;

/// <summary>
/// The Pyramid: a chrome war machine in the Coda that flies and fights like a ship. It hunts the nearest crewed ship,
/// paints patches of its hull and lasers them, shoves away anything that closes in, and sends out waves of warped space.
/// Every number here is tuned in its prototype, including how rarely it comes.
/// </summary>
[RegisterComponent]
public sealed partial class WGPyramidComponent : Component
{
    // Spawning.

    /// <summary>Chance a minute, per crewed ship in the Coda, that it comes; doubled at full depth.</summary>
    [DataField]
    public float ChancePerMinute = 0.003f;

    /// <summary>It never comes before the round has run this long.</summary>
    [DataField]
    public TimeSpan EarliestAt = TimeSpan.FromMinutes(45);

    /// <summary>At most this many come in a round.</summary>
    [DataField]
    public int PerRound = 1;

    /// <summary>How far from the ship it appears, in metres.</summary>
    [DataField]
    public float ArriveDistance = 650f;

    // Flying.

    /// <summary>Top speed, in metres a second.</summary>
    [DataField]
    public float Speed = 16f;

    /// <summary>How quickly it changes speed, in metres a second squared.</summary>
    [DataField]
    public float Acceleration = 4f;

    /// <summary>The distance it keeps from its target while it circles it, in metres.</summary>
    [DataField]
    public float StandOff = 90f;

    /// <summary>How far it will look for a ship to hunt, in metres.</summary>
    [DataField]
    public float SearchRange = 1500f;

    /// <summary>It sinks away after this long with nothing to hunt.</summary>
    [DataField]
    public TimeSpan LeaveAfter = TimeSpan.FromMinutes(10);

    /// <summary>Lasers it lands on its target before it has done enough there and breaks off from that grid for good.</summary>
    [DataField]
    public int BreakOffHits = 30;

    // The force bubble.

    /// <summary>Anything that comes this close to it is shoved away, in metres.</summary>
    [DataField]
    public float BubbleRadius = 35f;

    /// <summary>How hard the bubble shoves, as a change in speed a second.</summary>
    [DataField]
    public float BubblePush = 12f;

    // Barrages.

    /// <summary>It only fires on a ship this close, in metres.</summary>
    [DataField]
    public float FireRange = 320f;

    [DataField]
    public TimeSpan BarrageEvery = TimeSpan.FromSeconds(12);

    /// <summary>How long the marks glow before the lasers fire; matched to the charge sound.</summary>
    [DataField]
    public TimeSpan BarrageDelay = TimeSpan.FromSeconds(6);

    /// <summary>How many patches it marks, one of them on a crewmember.</summary>
    [DataField]
    public int Patches = 5;

    /// <summary>The explosion each laser sets off: shattered chrome and broken pixels, not fire.</summary>
    [DataField]
    public string ExplosionType = "WGPyramidShatter";

    [DataField]
    public float ExplosionIntensity = 22f;

    [DataField]
    public float ExplosionSlope = 6f;

    [DataField]
    public float ExplosionMaxTile = 7f;

    /// <summary>Chance that an attack is the laser barrage; the rest are swarms of antimatter missiles.</summary>
    [DataField]
    public float LaserChance = 0.2f;

    // Antimatter swarms.

    [DataField]
    public string Missile = "WGPyramidMissile";

    /// <summary>Missiles in a swarm, loosed one after another <see cref="SwarmStep"/> seconds apart.</summary>
    [DataField]
    public int SwarmCount = 12;

    [DataField]
    public float SwarmStep = 0.14f;

    /// <summary>A missile's speed, in metres a second, and how sharply it turns, in radians a second.</summary>
    [DataField]
    public float MissileSpeed = 34f;

    [DataField]
    public float MissileTurn = 1.9f;

    /// <summary>A missile that has found nothing unmakes itself after this long.</summary>
    [DataField]
    public TimeSpan MissileLife = TimeSpan.FromSeconds(16);

    /// <summary>Heat one missile puts into the shield that stops it.</summary>
    [DataField]
    public float MissileShieldDamage = 4500f;

    /// <summary>What a missile does to a hull: it unmakes structure and leaves flesh alone.</summary>
    [DataField]
    public string MissileExplosion = "WGPyramidAntimatter";

    [DataField]
    public float MissileIntensity = 600f;

    [DataField]
    public float MissileSlope = 4f;

    [DataField]
    public float MissileMaxTile = 120f;

    /// <summary>Drift a missile leaves in everyone within <see cref="RuptureReach"/> metres of where it lands.</summary>
    [DataField]
    public float RuptureDrift = 1f;

    [DataField]
    public float RuptureReach = 14f;

    // Flickering.

    /// <summary>It stops being where it is and is somewhere else, after a random wait between these two.</summary>
    [DataField]
    public TimeSpan FlickerMin = TimeSpan.FromSeconds(14);

    [DataField]
    public TimeSpan FlickerMax = TimeSpan.FromSeconds(30);

    /// <summary>Chance that a flicker is followed by another within a second.</summary>
    [DataField]
    public float FlickerAgain = 0.3f;

    /// <summary>How far a flicker carries it with nothing to circle, in metres.</summary>
    [DataField]
    public float FlickerRoam = 90f;

    // NPC crews.

    /// <summary>Crewed NPC ships this close take it for a vessel that has fired on them, in metres.</summary>
    [DataField]
    public float AlarmRange = 700f;

    // Waves.

    [DataField]
    public TimeSpan WaveEvery = TimeSpan.FromSeconds(10);

    /// <summary>How far its waves reach, in metres.</summary>
    [DataField]
    public float WaveReach = 400f;

    [DataField]
    public float WaveSpeed = 110f;

    /// <summary>Drift a wave leaves in whoever it passes through.</summary>
    [DataField]
    public float WaveDrift = 1.5f;

    // Health.

    /// <summary>Damage it takes to bring it down.</summary>
    [DataField]
    public float Health = 9000f;

    /// <summary>Damage it mends a second once it has gone this long without being hit.</summary>
    [DataField]
    public float Regeneration = 6f;

    [DataField]
    public TimeSpan RegenerationAfter = TimeSpan.FromSeconds(20);

    /// <summary>How long an EMP stalls it.</summary>
    [DataField]
    public TimeSpan EmpStall = TimeSpan.FromSeconds(12);

    /// <summary>How long it shudders as it collapses before it folds away.</summary>
    [DataField]
    public TimeSpan CollapseTime = TimeSpan.FromSeconds(10);

    /// <summary>What it leaves behind, and how many.</summary>
    [DataField]
    public string Loot = "WGChromeShard";

    [DataField]
    public int LootCount = 3;

    // Sounds.

    /// <summary>Carried by every wave, heard as its front reaches each player.</summary>
    [DataField]
    public SoundSpecifier Ambience = new SoundPathSpecifier("/Audio/_WG/Pyramid/ambience.ogg");

    [DataField]
    public SoundSpecifier Charge = new SoundPathSpecifier("/Audio/_WG/Pyramid/laser_charge.ogg");

    [DataField]
    public SoundSpecifier Fire = new SoundPathSpecifier("/Audio/_WG/Pyramid/laser_fire.ogg");

    [DataField]
    public SoundSpecifier Collapse = new SoundPathSpecifier("/Audio/_WG/Pyramid/collapse.ogg");

    /// <summary>Played as it arrives.</summary>
    [DataField]
    public SoundSpecifier Arrive = new SoundPathSpecifier("/Audio/_WG/Pyramid/arrive.ogg");

    /// <summary>
    /// How loud its arrival is aboard the ship it came for, in decibels. Nothing plays above 0: the sound is loud in
    /// the file instead.
    /// </summary>
    [DataField]
    public float ArriveVolume = 0f;

    /// <summary>How long after it arrives its first wave goes out, so the ambience doesn't play over the arrival.</summary>
    [DataField]
    public TimeSpan FirstWave = TimeSpan.FromSeconds(10);

    /// <summary>How loud the rack opening is right beside it, in decibels.</summary>
    [DataField]
    public float LaunchVolume = 10f;

    [DataField]
    public SoundSpecifier Launch = new SoundPathSpecifier("/Audio/_WG/Pyramid/swarm_launch.ogg");

    /// <summary>A missile stopped by a shield.</summary>
    [DataField]
    public SoundSpecifier Shear = new SoundCollectionSpecifier("WGPyramidShear");

    [DataField]
    public SoundSpecifier Flicker = new SoundCollectionSpecifier("WGPyramidFlicker");

    // State.

    [ViewVariables]
    public EntityUid? Target;

    [ViewVariables]
    public TimeSpan LastTarget;

    /// <summary>True when brought in by hand: it hunts any crewed ship, not just those in the Coda.</summary>
    [ViewVariables]
    public bool Anywhere;

    [ViewVariables]
    public TimeSpan NextBarrage;

    [ViewVariables]
    public TimeSpan NextWave;

    [ViewVariables]
    public TimeSpan LastHit;

    [ViewVariables]
    public TimeSpan StalledUntil;

    /// <summary>When it began to collapse; null while it fights.</summary>
    [ViewVariables]
    public TimeSpan? Collapsing;

    /// <summary>The marks of the barrage about to fire, and when it fires.</summary>
    [ViewVariables]
    public readonly List<EntityUid> Marks = new();

    [ViewVariables]
    public TimeSpan? FireAt;

    /// <summary>Seconds between one laser of a volley and the next, so their blasts don't all queue in one tick.</summary>
    [DataField]
    public float VolleyStep = 0.15f;

    /// <summary>Lasers of the current volley still to fire: where, and when.</summary>
    [ViewVariables]
    public readonly List<(EntityCoordinates At, TimeSpan When)> Volley = new();

    /// <summary>Lasers landed on each grid it has fired on.</summary>
    public readonly Dictionary<EntityUid, int> Landed = new();

    /// <summary>Grids it has broken off from; it never hunts them again.</summary>
    public readonly HashSet<EntityUid> Spared = new();

    [ViewVariables]
    public TimeSpan NextMend;

    /// <summary>Which way round its target it circles.</summary>
    [ViewVariables]
    public float Orbit = 1f;

    /// <summary>Missiles of the current swarm still in the rack, the grid they are for, and when the next leaves.</summary>
    [ViewVariables]
    public int SwarmLeft;

    [ViewVariables]
    public EntityUid? SwarmTarget;

    [ViewVariables]
    public TimeSpan NextMissile;

    [ViewVariables]
    public TimeSpan NextFlicker;
}

/// <summary>
/// An antimatter missile in flight. It is flown by <see cref="WGPyramidSystem"/>, not by physics: it weaves toward a
/// point on a hull, is stopped by a raised shield, and unmakes whatever hull it reaches.
/// </summary>
[RegisterComponent]
public sealed partial class WGPyramidMissileComponent : Component
{
    [ViewVariables]
    public EntityUid? Pyramid;

    /// <summary>The point on a hull it is flying for.</summary>
    [ViewVariables]
    public EntityCoordinates Aim;

    [ViewVariables]
    public System.Numerics.Vector2 Velocity;

    [ViewVariables]
    public TimeSpan Born;

    /// <summary>Where in its weave it started, and which way it weaves.</summary>
    [ViewVariables]
    public float Weave;

    /// <summary>Shields it has already passed: a field that let it through once is not asked again.</summary>
    public readonly HashSet<EntityUid> Passed = new();

    /// <summary>Grids it flies straight through, shield and hull, such as whatever launched it.</summary>
    public readonly HashSet<EntityUid> Spared = new();

    // Copied from its Pyramid at launch, so it flies on if the Pyramid is gone.

    public float Speed;
    public float Turn;
    public TimeSpan Life;
    public float ShieldDamage;
    public string Explosion = string.Empty;
    public float Intensity;
    public float Slope;
    public float MaxTile;
    public float Drift;
    public float Reach;
    public SoundSpecifier? Shear;
}

/// <summary>Raised on a Pyramid-flown missile just before it bursts on a hull; cancel it to keep the blast back.</summary>
[ByRefEvent]
public record struct WGPyramidMissileBlastEvent(Robust.Shared.Map.MapCoordinates At)
{
    public bool Cancelled;
}

/// <summary>Raised on a Pyramid-flown missile as it ends; handle it to draw the end yourself.</summary>
[ByRefEvent]
public record struct WGPyramidMissileEndedEvent(Robust.Shared.Map.MapId Map, System.Numerics.Vector2 At, Content.Shared._WG.Pyramid.WGPyramidRupture Kind)
{
    public bool Handled;
}
