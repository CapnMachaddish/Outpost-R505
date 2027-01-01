using Content.Server._WG.RaceSkrell.Mind;
using Content.Shared._NF.Cloning;

namespace Content.Server._WG.RaceSkrell.Depth;

/// <summary>Something worth remembering. Each kind counts once a round.</summary>
public enum WGSkrellInsight : byte
{
    Circle,
    FullCircle,
    SecondSkin,
    BroughtBack,
    LastThoughts,
    StillPoint,
    RelicHeard,
    RelicOpened,
    NewWorld,
    Coda,
    DreamGuest,
    FullDream,
    Study,
    Chronicle,
}

/// <summary>A Skrell whose powers deepen with what it lives through in a round. A clone keeps it.</summary>
[RegisterComponent, Access(typeof(WGSkrellDepthSystem))]
public sealed partial class WGSkrellDepthComponent : Component, ITransferredByCloning
{
    /// <summary>How many insights it takes to deepen a power once.</summary>
    [DataField]
    public int PerDeepening = 3;

    /// <summary>How often one power can be deepened.</summary>
    [DataField]
    public int MostPerPower = 2;

    /// <summary>Hours played as a Skrell that each give one deepening from the start.</summary>
    [DataField]
    public List<TimeSpan> HeadStarts = new() { TimeSpan.FromHours(10), TimeSpan.FromHours(40) };

    [DataField]
    public HashSet<WGSkrellInsight> Insights = new();

    [DataField]
    public List<WGSkrellDeepened> Chosen = new();

    [DataField]
    public int HeadStart;

    /// <summary>How many of the choices are in this body's numbers already.</summary>
    [ViewVariables]
    public int Applied;

    /// <summary>People whose minds it held and who aren't back on their feet yet.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Patients = new();

    [ViewVariables]
    public EntityUid? Action;
}

/// <summary>One deepening that was chosen.</summary>
[DataDefinition]
public sealed partial class WGSkrellDeepened
{
    [DataField]
    public WGSkrellPower Power;

    [DataField]
    public WGSkrellDeepening Kind;
}
