using Content.Shared.Whitelist;

namespace Content.Server._WG.Numob;

/// <summary>
/// Makes a calm mob spend time at idle spots on its grid: it stands by them, sits on them or lies in them.
/// </summary>
[RegisterComponent]
public sealed partial class MobHauntComponent : Component
{
    /// <summary>The kinds of idle spot the mob uses.</summary>
    [DataField(required: true)]
    public List<MobSpotUse> Uses = new();

    /// <summary>How far from the mob a spot may be.</summary>
    [DataField]
    public float Range = 12f;

    /// <summary>How long after last seeing a hostile the mob uses spots again.</summary>
    [DataField]
    public TimeSpan CalmTime = TimeSpan.FromSeconds(60);

    /// <summary>The spot the mob used last, which it skips until <see cref="LastSpotUntil"/>.</summary>
    [ViewVariables]
    public EntityUid? LastSpot;

    /// <summary>When the mob may use <see cref="LastSpot"/> again.</summary>
    [ViewVariables]
    public TimeSpan LastSpotUntil;
}

/// <summary>One kind of idle spot and what a mob does there.</summary>
[DataDefinition]
public sealed partial class MobSpotUse
{
    /// <summary>Which entities are this kind of spot.</summary>
    [DataField(required: true)]
    public EntityWhitelist Whitelist = new();

    /// <summary>What the mob does at the spot.</summary>
    [DataField]
    public MobSpotPose Pose = MobSpotPose.Stand;

    /// <summary>How many mobs use one spot at a time.</summary>
    [DataField]
    public int Seats = 1;

    /// <summary>Shortest stay, in seconds.</summary>
    [DataField]
    public float StayMin = 15f;

    /// <summary>Longest stay, in seconds.</summary>
    [DataField]
    public float StayMax = 40f;

    /// <summary>How long a mob stays away from a spot it just left.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(60);

    /// <summary>Name of this kind in the per-grid spot lists.</summary>
    [ViewVariables]
    public string? Key;
}

/// <summary>What a mob does at an idle spot.</summary>
public enum MobSpotPose : byte
{
    /// <summary>Stands beside it, facing it.</summary>
    Stand,

    /// <summary>Sits on it. The spot needs a strap that is not a bed.</summary>
    Sit,

    /// <summary>Lies in it and sleeps. The spot needs a strap that lays its user down.</summary>
    Lie,
}
