using System.Numerics;

namespace Content.Server._WG.ShipTactics;

/// <summary>
/// On a ship's grid: the hull it defends (<see cref="WGShipTacticsSystem.SetGuard"/>). Hits on it count toward that
/// hull's attackers, and while it holds station its doctrine may shift it into their line of fire.
/// </summary>
[RegisterComponent]
public sealed partial class WGShipGuardComponent : Component
{
    /// <summary>The hull it defends.</summary>
    [ViewVariables]
    public EntityUid Charge;

    /// <summary>Its own station, as metres from the middle of the hull it defends in the world's frame; taken the first time it is seen holding.</summary>
    [ViewVariables]
    public Vector2? Post;

    /// <summary>The attacker whose line of fire it stands in, if any.</summary>
    [ViewVariables]
    public EntityUid? Blocking;

    /// <summary>Whether it has left its post for a line of fire and is still to go back, kept while it is out of our hands.</summary>
    [ViewVariables]
    public bool OffPost;

    /// <summary>Until when a hurt ship keeps to its post.</summary>
    [ViewVariables]
    public TimeSpan RestUntil;

    /// <summary>When it may next speak of what it is doing.</summary>
    [ViewVariables]
    public TimeSpan NextLine;

    [ViewVariables]
    public string? LastLine;
}
