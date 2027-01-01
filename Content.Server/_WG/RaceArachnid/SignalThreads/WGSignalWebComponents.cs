using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceArachnid.SignalThreads;

/// <summary>Lays signal webs, and feels them stir while standing still.</summary>
[RegisterComponent, Access(typeof(WGSignalWebSystem))]
public sealed partial class WGSignalThreadsComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionSignalWeb";

    [DataField]
    public EntityUid? ActionEntity;

    [DataField]
    public EntProtoId Web = "WGSignalWeb";

    [DataField]
    public int SilkCost = 3;

    [DataField]
    public TimeSpan LayTime = TimeSpan.FromSeconds(3);

    /// <summary>How long to stand still before the threads can be felt.</summary>
    [DataField]
    public TimeSpan StillTime = TimeSpan.FromSeconds(5);

    /// <summary>How far away a web can be felt, in tiles.</summary>
    [DataField]
    public float Range = 25f;

    /// <summary>When it last took a step or was moved.</summary>
    [ViewVariables]
    public TimeSpan LastMoved;
}

/// <summary>A web on the floor that tells its weaver when something touches it.</summary>
[RegisterComponent, Access(typeof(WGSignalWebSystem))]
public sealed partial class WGSignalWebComponent : Component
{
    /// <summary>The least time between two messages about the same web.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(10);

    [ViewVariables]
    public TimeSpan NextSignal;
}
