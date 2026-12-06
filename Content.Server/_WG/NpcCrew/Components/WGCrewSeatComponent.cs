namespace Content.Server._WG.NpcCrew.Components;

/// <summary>The chair a pilot or gunner sits in at his console, and the chairs he gave up on.</summary>
[RegisterComponent]
public sealed partial class WGCrewSeatComponent : Component
{
    /// <summary>The chair he buckled himself into at his post.</summary>
    [ViewVariables] public EntityUid? Seat;

    /// <summary>The chair he set out for, until he reaches his console.</summary>
    [ViewVariables] public EntityUid? Walking;

    /// <summary>When he next looks for a chair while standing at his post.</summary>
    [ViewVariables] public TimeSpan NextTry;

    /// <summary>Until when he takes no chair at all, after someone else unbuckled him.</summary>
    [ViewVariables] public TimeSpan SitAgainAfter;

    /// <summary>Chairs he could not walk to, and until when he walks straight to the console instead.</summary>
    [ViewVariables] public Dictionary<EntityUid, TimeSpan> Unreachable = new();

    /// <summary>Chairs the console turned out to be out of reach from, and until when he leaves them be.</summary>
    [ViewVariables] public Dictionary<EntityUid, TimeSpan> Unusable = new();
}
