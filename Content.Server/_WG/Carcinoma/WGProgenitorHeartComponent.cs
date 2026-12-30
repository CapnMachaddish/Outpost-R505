using Content.Shared._WG.Contracts;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Carcinoma;

/// <summary>A finite supply of progenitor ichor defended by the Gut's immune system.</summary>
[RegisterComponent]
public sealed partial class WGProgenitorHeartComponent : Component
{
    /// <summary>One response per half minute of attended pumping.</summary>
    [DataField(required: true)]
    public List<WGHeartWave> Waves = new();

    /// <summary>Public orders posted once, when this heart first yields ichor.</summary>
    [DataField]
    public List<ProtoId<WGContractPrototype>> Orders = new();

    /// <summary>Solo limit on simultaneous defenders from this heart.</summary>
    [DataField]
    public int MaxAlive = 32;

    /// <summary>Living players on the planet, capped at eight. Only nearby players can hold the tap.</summary>
    public int PlanetPlayers;

    /// <summary>Each player beyond the first adds two spawn slots and two attackers per group.</summary>
    public int ExtraDefenders => 2 * Math.Max(0, PlanetPlayers - 1);

    /// <summary>Time of the next full draw after harvesting any amount.</summary>
    public TimeSpan? RecoverAt;

    /// <summary>A sealed vein cannot be tapped while it heals.</summary>
    public bool Spent => RecoverAt != null;

    /// <summary>The faint pulse returns halfway through recovery.</summary>
    public bool RecoveringPulse;

    /// <summary>Volume of the full beat, kept while the faint pulse plays.</summary>
    public float BeatVolume;

    /// <summary>The attached bladder remains vulnerable to a wipe even at full capacity.</summary>
    public bool Growing;

    /// <summary>Unposted orders survive harvest and wipes until their stations arrive.</summary>
    public HashSet<ProtoId<WGContractPrototype>>? PendingOrders;

    public TimeSpan RetryOrdersAt;

    /// <summary>Only this draw's Avatar can hold back the final 100u.</summary>
    public EntityUid? Avatar;

    /// <summary>Unscaled death threshold of the current Avatar.</summary>
    public FixedPoint2 AvatarBaseHealth;

    /// <summary>Track bodies between ticks even if their players have ghosted.</summary>
    public readonly HashSet<EntityUid> Attendants = new();

    /// <summary>Survivors count against later waves and reinforcements.</summary>
    public readonly HashSet<EntityUid> Defenders = new();

    /// <summary>Hatch after the death event, even when the collector is detached.</summary>
    public readonly List<(Vector2i Tile, int Count)> Broods = new();

    /// <summary>Accelerated heartbeat attached to the heart after the first tenth is drawn.</summary>
    public EntityUid? Heartbeat;

    /// <summary>Number of waves started.</summary>
    public int NextWave;

    /// <summary>Whole seconds pumped during this attempt.</summary>
    public int Seconds;

    /// <summary>Ichor drawn this attempt, transferred to the item only on harvest.</summary>
    public FixedPoint2 Delivered;
}

/// <summary>A harvested bladder that falls silent when emptied.</summary>
[RegisterComponent]
public sealed partial class WGIchorBladderComponent : Component;

/// <summary>Defenders and cumulative yield at the end of one interval.</summary>
[DataDefinition]
public sealed partial class WGHeartWave
{
    /// <summary>Units available by the end of this wave.</summary>
    [DataField(required: true)]
    public int Yield;

    /// <summary>Spawn order, highest priority first.</summary>
    [DataField(required: true)]
    public List<EntProtoId> Guards = new();
}

/// <summary>Separates each heart's Numob coordination from the surrounding wildlife.</summary>
[RegisterComponent]
public sealed partial class WGHeartDefenderComponent : Component
{
    /// <summary>Quicken nearby pack members from this heart.</summary>
    [DataField]
    public bool Conductor;

    /// <summary>Number of swarmers released once on death, subject to the live defender cap.</summary>
    [DataField]
    public int BroodSize;

    /// <summary>Intact specimen shed once by a specialist raised by the heart.</summary>
    [DataField]
    public EntProtoId? Specimen;

    /// <summary>Whether a conductor is currently in sight.</summary>
    public bool Quickened;

    /// <summary>Heart that raised this defender.</summary>
    public EntityUid? Heart;
}
