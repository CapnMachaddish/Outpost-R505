namespace Content.Shared._WG.Lattice;

/// <summary>A reality anchor: adds its hold to the Lattice field on its map while active.</summary>
[RegisterComponent]
public sealed partial class WGLatticeAnchorComponent : Component
{
    /// <summary>Hold at the anchor itself; a primary anchor is 1.</summary>
    [DataField]
    public float Strength = 1f;

    /// <summary>Whether it holds the field now. A relay holds it only while powered and parked.</summary>
    [DataField]
    public bool Active = true;

    /// <summary>One of the Lattice's original anchors, whose loss is a breach.</summary>
    [DataField]
    public bool Primary;

    /// <summary>How far round it corruption can't grow while it stands, in metres; 0 for none.</summary>
    [DataField]
    public float Ward;

    /// <summary>Whether FTL drives work in the space it holds. A Rest's doesn't: it calms the Coda without mending drives.</summary>
    [DataField]
    public bool MendsFtl = true;
}

/// <summary>Caelestinus Central's own anchor: keeps corruption off the station while it stands.</summary>
[RegisterComponent]
public sealed partial class WGLatticeCentralAnchorComponent : Component;

/// <summary>A player-built anchor: holds the field only while powered, anchored, parked and fed exotic matter.</summary>
[RegisterComponent]
public sealed partial class WGLatticeRelayComponent : Component
{
    /// <summary>Hold while working.</summary>
    [DataField]
    public float Strength = 0.4f;

    /// <summary>Seconds its grid must sit still before it takes hold.</summary>
    [DataField]
    public float SettleSeconds = 60f;

    /// <summary>Fastest its grid may drift and still count as parked, in metres a second.</summary>
    [DataField]
    public float MaxSpeed = 1f;

    /// <summary>Seconds its grid has sat still so far.</summary>
    [ViewVariables]
    public float Settled;

    /// <summary>Whether it runs on exotic matter; a station's mapped anchor doesn't.</summary>
    [DataField]
    public bool NeedsFuel = true;

    /// <summary>Seconds of holding it has left; it burns them only while it holds.</summary>
    [DataField]
    public float Fuel;

    /// <summary>Seconds of holding one shard of exotic matter buys.</summary>
    [DataField]
    public float FuelPerShard = 600f;

    /// <summary>Most shards it holds at once.</summary>
    [DataField]
    public int MaxShards = 6;

    /// <summary>What it draws before the Unstringing, in watts; -1 until first read.</summary>
    [ViewVariables]
    public float BaseLoad = -1f;
}

/// <summary>One of an anchor station's own guns: it fires only from an anchor station.</summary>
[RegisterComponent]
public sealed partial class WGLatticeDefenceWeaponComponent : Component;

/// <summary>An anchor station's shield generator, whose field is drawn as a tinted, rooted Ward.</summary>
[RegisterComponent]
public sealed partial class WGLatticeAnchorShieldComponent : Component;

/// <summary>On a primary anchor's station grid: when its drones last came out to defend it.</summary>
[RegisterComponent]
public sealed partial class WGLatticeAnchorStationComponent : Component
{
    [ViewVariables]
    public TimeSpan NextDefence;

    /// <summary>The anchor core on it.</summary>
    [ViewVariables]
    public EntityUid Core;

    /// <summary>Hits each attacking grid has landed lately, and when the last one came.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, (float Strikes, TimeSpan Last)> Strikes = new();

    /// <summary>Grids the station is shooting back at, until when.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> Hostiles = new();

    /// <summary>When the station may next announce that it is under fire.</summary>
    [ViewVariables]
    public TimeSpan NextAlert;

    /// <summary>Whether the station is fighting back now, its shield down.</summary>
    [ViewVariables]
    public bool Engaged;

    /// <summary>Until when the station fights back whether or not its shield holds: something hit it directly.</summary>
    [ViewVariables]
    public TimeSpan ProvokedUntil;

    /// <summary>When the station next marks what is on it, so a hit on any of it is noticed.</summary>
    [ViewVariables]
    public TimeSpan NextMark;

    /// <summary>Players named as trespassers aboard, and when they may be named again.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> Trespassers = new();

    [ViewVariables]
    public TimeSpan NextTrespassCheck;

    /// <summary>Trespassers not yet named, waiting for the next announcement, and when it may go out.</summary>
    [ViewVariables]
    public List<EntityUid> PendingTrespassers = new();

    [ViewVariables]
    public TimeSpan NextTrespassAlert;

    /// <summary>The ship carrying a Scion the lances are on now, if any.</summary>
    [ViewVariables]
    public EntityUid? ScionTarget;

    /// <summary>When the station may next announce a Scion ship.</summary>
    [ViewVariables]
    public TimeSpan NextScionAlert;

    /// <summary>The ship the station is fighting now, whatever the reason.</summary>
    [ViewVariables]
    public EntityUid? Target;

    /// <summary>A neighbour's target this station fires on too, and until when.</summary>
    [ViewVariables]
    public EntityUid? Assist;

    [ViewVariables]
    public TimeSpan AssistUntil;

    /// <summary>When the station last took a hit, for its mending.</summary>
    [ViewVariables]
    public TimeSpan LastHit;

    /// <summary>When the next painted strike, glyph swarm, reality wave and Hymnbreaker shot may come.</summary>
    [ViewVariables]
    public TimeSpan NextStrike, NextSwarm, NextWave, NextHymn;

    /// <summary>The painted strike's marks, and when they fire.</summary>
    [ViewVariables]
    public List<EntityUid> Marks = new();

    [ViewVariables]
    public TimeSpan? StrikeAt;

    [ViewVariables]
    public EntityUid? StrikeTarget;

    /// <summary>The Hymnbreaker's mark, its target and when it fires.</summary>
    [ViewVariables]
    public EntityUid? HymnMark;

    [ViewVariables]
    public EntityUid? HymnTarget;

    [ViewVariables]
    public TimeSpan? HymnAt;

    /// <summary>Glyph missiles still to leave, their target, and when the next goes.</summary>
    [ViewVariables]
    public int SwarmLeft;

    [ViewVariables]
    public EntityUid? SwarmTarget;

    [ViewVariables]
    public TimeSpan NextMissile;
}

/// <summary>Something on an anchor station whose damage the station answers at once.</summary>
[RegisterComponent]
public sealed partial class WGLatticeStationPartComponent : Component;
