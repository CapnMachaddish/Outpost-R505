using Content.Shared.DoAfter;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.RaceReptilian;

/// <summary>A body that can soak up warmth by lying in it.</summary>
[RegisterComponent]
public sealed partial class WGBaskComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionBask";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>How long the body has to lie still.</summary>
    [DataField]
    public TimeSpan BaskTime = TimeSpan.FromSeconds(60);

    /// <summary>How long the warmth lasts for a lizard who basked alone.</summary>
    [DataField]
    public TimeSpan WarmTime = TimeSpan.FromMinutes(15);

    /// <summary>
    /// What each other lizard adds that basks beside this one for at least half of its bask, up to
    /// <see cref="MaxCompanyTime"/> in all.
    /// </summary>
    [DataField]
    public TimeSpan CompanyTime = TimeSpan.FromMinutes(3);

    [DataField]
    public TimeSpan MaxCompanyTime = TimeSpan.FromMinutes(9);

    /// <summary>Tiles within which another basking lizard is company.</summary>
    [DataField]
    public float CompanyRange = 2f;

    /// <summary>Kelvin the outdoor air of a world has to reach for its sun to be worth basking in: 28 °C.</summary>
    [DataField]
    public float HotAir = 301.15f;
}

/// <summary>A body basking right now.</summary>
[RegisterComponent, Access(typeof(WGBaskSystem))]
public sealed partial class WGBaskingComponent : Component
{
    [ViewVariables]
    public DoAfterId? DoAfter;

    /// <summary>The other lizards who basked beside it, and for how many seconds of this bask.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, int> Company = new();
}

/// <summary>A body warmed through by basking: it loses heat more slowly until the time is up or it gets soaked.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGBaskedComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan EndsAt;

    /// <summary>Share of the usual heat the body still loses.</summary>
    [DataField]
    public float CoolingCoefficient = 0.5f;
}
