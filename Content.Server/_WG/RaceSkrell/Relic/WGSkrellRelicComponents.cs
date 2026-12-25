namespace Content.Server._WG.RaceSkrell.Relic;

/// <summary>A Skrell who can listen to an alien artifact and answer its locks with its mind.</summary>
[RegisterComponent, Access(typeof(WGSkrellRelicSystem))]
public sealed partial class WGSkrellRelicEarComponent : Component
{
    [DataField]
    public TimeSpan ListenTime = TimeSpan.FromSeconds(20);

    [DataField]
    public TimeSpan AnswerTime = TimeSpan.FromSeconds(5);

    /// <summary>The light on the artifact while it listens.</summary>
    [ViewVariables]
    public EntityUid? Light;
}

/// <summary>On an artifact whose locks are being worked at: those of them a Skrell answered.</summary>
[RegisterComponent, Access(typeof(WGSkrellRelicSystem))]
public sealed partial class WGSkrellAnsweredRelicComponent : Component
{
    [ViewVariables]
    public HashSet<int> Locks = new();

    /// <summary>Who answered them.</summary>
    [ViewVariables]
    public HashSet<EntityUid> By = new();
}
