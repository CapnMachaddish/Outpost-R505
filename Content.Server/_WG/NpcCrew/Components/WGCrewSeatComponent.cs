namespace Content.Server._WG.NpcCrew.Components;

/// <summary>
/// The chair a pilot or gunner sits in at its console. Chairs it gave up on are rejects in <c>MobErrandSystem</c>.
/// </summary>
[RegisterComponent]
public sealed partial class WGCrewSeatComponent : Component
{
    /// <summary>The chair it buckled itself into at its post.</summary>
    [ViewVariables] public EntityUid? Seat;

    /// <summary>The chair it set out for, until it reaches its console.</summary>
    [ViewVariables] public EntityUid? Walking;

    /// <summary>When it next looks for a chair while standing at its post.</summary>
    [ViewVariables] public TimeSpan NextTry;

    /// <summary>Until when it takes no chair at all, after someone else unbuckled it.</summary>
    [ViewVariables] public TimeSpan SitAgainAfter;
}
