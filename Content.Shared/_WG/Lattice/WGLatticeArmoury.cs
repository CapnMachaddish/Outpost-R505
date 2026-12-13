using Robust.Shared.Audio;

namespace Content.Shared._WG.Lattice;

/// <summary>The tuning for an anchor station's heavier defences, on its Lattice profile.</summary>
[DataDefinition]
public sealed partial class WGLatticeArmoury
{
    /// <summary>How near a foe must be for the stillness field to hold it, in metres.</summary>
    [DataField]
    public float StillnessRange = 800f;

    /// <summary>The speed the stillness field bleeds a hostile ship down to, in metres a second.</summary>
    [DataField]
    public float StillnessSpeed = 6f;

    /// <summary>Share of its speed above that cap a held ship keeps each second.</summary>
    [DataField]
    public float StillnessKeep = 0.25f;

    /// <summary>How far the Hymnbreaker reaches, in metres.</summary>
    [DataField]
    public float HymnRange = 5000f;

    /// <summary>Seconds between Hymnbreaker shots.</summary>
    [DataField]
    public float HymnEvery = 25f;

    /// <summary>Seconds a Hymnbreaker shot charges on its mark before it fires.</summary>
    [DataField]
    public float HymnCharge = 4f;

    /// <summary>Fewest tiles a hostile ship needs to be worth a Hymnbreaker shot; a Scion ship always is.</summary>
    [DataField]
    public int HymnMinTiles = 120;

    /// <summary>Heat a Hymnbreaker shot costs a raised shield; what it can't hold reaches the hull.</summary>
    [DataField]
    public float HymnShieldDamage = 20000f;

    /// <summary>Cracks a Hymnbreaker shot puts in a Ward.</summary>
    [DataField]
    public float HymnFracture = 25f;

    [DataField]
    public float HymnIntensity = 300f;

    [DataField]
    public float HymnSlope = 3f;

    [DataField]
    public float HymnMaxTile = 60f;

    /// <summary>How near a standing beam a ship the Lattice is fighting is burned, in metres.</summary>
    [DataField]
    public float BeamWidth = 40f;

    /// <summary>Seconds between burns while such a ship stays on a beam.</summary>
    [DataField]
    public float BeamEvery = 1f;

    /// <summary>Heat each burn costs a raised shield; what it can't hold reaches the hull.</summary>
    [DataField]
    public float BeamShieldDamage = 1500f;

    /// <summary>Cracks each burn puts in a Ward.</summary>
    [DataField]
    public float BeamFracture = 2f;

    [DataField]
    public float BeamIntensity = 40f;

    [DataField]
    public float BeamSlope = 4f;

    [DataField]
    public float BeamMaxTile = 15f;

    /// <summary>Whether an anchor's two neighbours on the ring fire on its target too.</summary>
    [DataField]
    public bool Sympathy = true;

    /// <summary>Seconds between painted strikes on a ship the station is fighting.</summary>
    [DataField]
    public float StrikeEvery = 18f;

    /// <summary>Seconds the marks close in before the strike lands; the charge sound is this long.</summary>
    [DataField]
    public float StrikeCharge = 6f;

    /// <summary>How far a painted strike reaches, in metres.</summary>
    [DataField]
    public float StrikeRange = 3000f;

    /// <summary>Marks painted on the hull, one of them under someone aboard where it can.</summary>
    [DataField]
    public int StrikePatches = 4;

    /// <summary>Heat each strike costs a raised shield; what it can't hold reaches the hull.</summary>
    [DataField]
    public float StrikeShieldDamage = 4000f;

    /// <summary>Cracks each strike puts in a Ward.</summary>
    [DataField]
    public float StrikeFracture = 10f;

    [DataField]
    public float StrikeIntensity = 120f;

    [DataField]
    public float StrikeSlope = 4f;

    [DataField]
    public float StrikeMaxTile = 30f;

    /// <summary>Seconds between glyph swarms on a shielded ship the station is fighting.</summary>
    [DataField]
    public float SwarmEvery = 30f;

    /// <summary>How far the swarm is loosed at, in metres.</summary>
    [DataField]
    public float SwarmRange = 2500f;

    [DataField]
    public int SwarmCount = 8;

    /// <summary>Seconds between missiles of a swarm.</summary>
    [DataField]
    public float SwarmStep = 0.18f;

    [DataField]
    public float SwarmSpeed = 40f;

    /// <summary>How hard a glyph missile turns, in radians a second.</summary>
    [DataField]
    public float SwarmTurn = 2.2f;

    /// <summary>Seconds a glyph missile flies beyond what its target's distance takes at full speed.</summary>
    [DataField]
    public float SwarmLife = 14f;

    /// <summary>Heat each glyph missile costs a raised shield.</summary>
    [DataField]
    public float SwarmShieldDamage = 3000f;

    [DataField]
    public string SwarmExplosion = "Default";

    [DataField]
    public float SwarmIntensity = 15f;

    [DataField]
    public float SwarmSlope = 5f;

    [DataField]
    public float SwarmMaxTile = 5f;

    /// <summary>Speed into a station or its wall at which a ship is thrown back, in metres a second.</summary>
    [DataField]
    public float RejectSpeed = 4f;

    /// <summary>How far back along its path a rejected ship is set down, in metres.</summary>
    [DataField]
    public float RejectDistance = 500f;

    /// <summary>Seconds between reality waves from a station that is fighting.</summary>
    [DataField]
    public float WaveEvery = 10f;

    [DataField]
    public float WaveSpeed = 120f;

    [DataField]
    public float WaveReach = 600f;

    /// <summary>Drift each player aboard a hostile ship takes as a wave passes.</summary>
    [DataField]
    public float WaveDrift = 1.5f;

    /// <summary>Share of its speed a hostile ship keeps as a wave passes through it.</summary>
    [DataField]
    public float WaveStutter = 0.5f;

    /// <summary>Damage the core mends a second once left alone.</summary>
    [DataField]
    public float CoreMend = 150f;

    /// <summary>Damage each other part of the station mends a second once left alone.</summary>
    [DataField]
    public float PartMend = 20f;

    /// <summary>Seconds without a hit before the station mends.</summary>
    [DataField]
    public float MendAfter = 30f;

    /// <summary>Damage the core takes each time it is knocked loose and sets itself back down.</summary>
    [DataField]
    public float CoreLooseDamage = 3000f;

    /// <summary>How near the attacker the drones tear into being, in metres.</summary>
    [DataField]
    public float DroneFlicker = 150f;

    /// <summary>How far an anchor's call reaches NPC crews, in metres.</summary>
    [DataField]
    public float RallyRange = 1500f;

    /// <summary>The painted strike's charge, as long as its marks take to close in.</summary>
    [DataField]
    public SoundSpecifier StrikeChargeSound = new SoundPathSpecifier("/Audio/_WG/Lattice/Wrath/strike_charge.ogg");

    [DataField]
    public SoundSpecifier StrikeFire = new SoundPathSpecifier("/Audio/_WG/Lattice/Wrath/strike_fire.ogg");

    /// <summary>The Hymnbreaker drawing breath, as long as its charge.</summary>
    [DataField]
    public SoundSpecifier HymnChargeSound = new SoundPathSpecifier("/Audio/_WG/Lattice/Wrath/hymn_charge.ogg");

    [DataField]
    public SoundSpecifier HymnFire = new SoundPathSpecifier("/Audio/_WG/Lattice/Wrath/hymn_fire.ogg");

    [DataField]
    public SoundSpecifier GlyphLaunch = new SoundPathSpecifier("/Audio/_WG/Lattice/Wrath/glyph_launch.ogg");

    /// <summary>Reality torn where the Lattice's fire lands on a hull, or is held by a shield.</summary>
    [DataField]
    public SoundSpecifier TearHull = new SoundPathSpecifier("/Audio/_WG/Lattice/Wrath/tear_hull.ogg");

    [DataField]
    public SoundSpecifier TearShield = new SoundPathSpecifier("/Audio/_WG/Lattice/Wrath/tear_shield.ogg");

    /// <summary>A live beam lashing out at a ship on it.</summary>
    [DataField]
    public SoundSpecifier Lash = new SoundPathSpecifier("/Audio/_WG/Lattice/Wrath/lash.ogg");

    /// <summary>Something torn out of place or set down: a rejected ship, the drones arriving.</summary>
    [DataField]
    public SoundSpecifier Rift = new SoundPathSpecifier("/Audio/_WG/Lattice/Wrath/rift.ogg");

    /// <summary>A Ward breaking under the Lattice's fire.</summary>
    [DataField]
    public SoundSpecifier Shatter = new SoundPathSpecifier("/Audio/_WG/Lattice/Wrath/shatter.ogg");

    /// <summary>A reality wave passing through someone.</summary>
    [DataField]
    public SoundSpecifier Wave = new SoundPathSpecifier("/Audio/_WG/Lattice/Wrath/wave.ogg");

    /// <summary>A core setting itself back down.</summary>
    [DataField]
    public SoundSpecifier CoreHolds = new SoundPathSpecifier("/Audio/_WG/Lattice/Wrath/core_holds.ogg");
}
