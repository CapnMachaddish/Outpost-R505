namespace Content.Server._Mono.GridClaimer;

/// <summary>
/// Marks this entity as claimable by grid claimers.
/// </summary>
[RegisterComponent]
public sealed partial class ClaimableGridComponent : Component
{
    /// <summary>
    /// The grid claimers keeping us claimed, if any.
    /// </summary>
    [DataField]
    public HashSet<EntityUid> ClaimedBy = new();

    /// <summary>
    /// Whether we're currently claimed.
    /// </summary>
    [ViewVariables]
    public bool Claimed { get => ClaimedBy.Count != 0; }

    // WOLFGATE(AsteroidMining) START: a grid a world chunk owned goes back to one when nobody claims it any more
    /// <summary>Whether a world chunk owned this grid when it was claimed.</summary>
    [ViewVariables]
    public bool WGFieldDebris;
    // WOLFGATE END
}
