using Content.Server._Mono.Cloning;

namespace Content.Server._WG.RaceDiona;

/// <summary>A Diona's body, which its nymphs remember when it comes apart.</summary>
[RegisterComponent, Access(typeof(WGGestaltSystem))]
public sealed partial class WGGestaltComponent : Component
{
    /// <summary>The body as it was just before it came apart, which then takes its markings off limb by limb.</summary>
    [ViewVariables]
    public GeneticRecord? Whole;
}

/// <summary>What the head nymph knows of the body it was part of.</summary>
[RegisterComponent, Access(typeof(WGGestaltSystem))]
public sealed partial class WGGestaltMemoryComponent : Component
{
    /// <summary>The whole character, and the one mind it can bring back.</summary>
    [ViewVariables]
    public GeneticRecord Record = default!;

    /// <summary>Whether the reforming under way takes the other nymphs in.</summary>
    [ViewVariables]
    public bool Gathering;

    /// <summary>Between these, a second press goes ahead as a stranger.</summary>
    [ViewVariables]
    public TimeSpan ConfirmFrom;

    [ViewVariables]
    public TimeSpan ConfirmUntil;
}
