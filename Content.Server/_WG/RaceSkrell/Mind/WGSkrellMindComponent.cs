using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceSkrell.Mind;

/// <summary>The powers of a Skrell that are paid for with water.</summary>
public enum WGSkrellPower : byte
{
    QuietCircle,
    SecondSkin,
    HoldTheMind,
    LastThoughts,
    StillPoint,
    HearRelic,
    AnswerRelic,
    SharedDream,
}

/// <summary>
/// What a Skrell's powers cost and how far they go. The numbers belong to this one body, so what a Skrell learns in a
/// round can change them here.
/// </summary>
[RegisterComponent, Access(typeof(WGSkrellMindSystem))]
public sealed partial class WGSkrellMindComponent : Component
{
    /// <summary>With less water than this no power starts, and one that runs ends.</summary>
    [DataField]
    public float Reserve = 300f;

    [DataField]
    public Dictionary<WGSkrellPower, WGSkrellPowerNumbers> Powers = new();

    /// <summary>The action button of each power.</summary>
    [ViewVariables]
    public Dictionary<WGSkrellPower, EntityUid?> Actions = new();

    /// <summary>When each power can be used again.</summary>
    [ViewVariables]
    public Dictionary<WGSkrellPower, TimeSpan> ReadyAt = new();
}

/// <summary>The price and the reach of one power.</summary>
[DataDefinition]
public sealed partial class WGSkrellPowerNumbers
{
    [DataField]
    public EntProtoId? Action;

    /// <summary>Water taken for each use.</summary>
    [DataField]
    public float Water;

    /// <summary>Water taken each minute, for each person it is used on.</summary>
    [DataField]
    public float WaterPerMinute;

    /// <summary>How far it goes, in tiles.</summary>
    [DataField]
    public float Reach = 1.5f;

    /// <summary>How many people it works on at once.</summary>
    [DataField]
    public int People = 1;

    /// <summary>The wait before it can be used again.</summary>
    [DataField]
    public TimeSpan Wait;

    /// <summary>What a Skrell can better about it with what it learns in a round.</summary>
    [DataField]
    public List<WGSkrellDeepening> Deepens = new();
}

/// <summary>A way to deepen a power.</summary>
public enum WGSkrellDeepening : byte
{
    /// <summary>A quarter further.</summary>
    Reach,

    /// <summary>A quarter less water.</summary>
    Water,

    /// <summary>One more person.</summary>
    People,

    /// <summary>A quarter less to wait.</summary>
    Wait,
}
