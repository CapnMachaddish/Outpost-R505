using Content.Shared._WG.Wolfden;

namespace Content.Server._WG.Wolfden;

/// <summary>
/// The stone in the middle of a hub. It can be hurt and never breaks, and what has been done to it stays for the season
/// but for what heals.
/// </summary>
[RegisterComponent, Access(typeof(WGDenSystem))]
public sealed partial class WGDenStoneComponent : Component
{
    /// <summary>The harm from which it looks marked, and the one from which it looks scarred.</summary>
    [DataField]
    public float Marked = 60f;

    [DataField]
    public float Scarred = 200f;

    /// <summary>The strength of all its causes together from which it is restless, and the one from which it is awake.</summary>
    [DataField]
    public float Restless = 1f;

    [DataField]
    public float Awake = 2f;

    [ViewVariables]
    public WGDenStoneMood Mood;

    /// <summary>Who has struck it, and when that was noted last.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> Noted = new();
}