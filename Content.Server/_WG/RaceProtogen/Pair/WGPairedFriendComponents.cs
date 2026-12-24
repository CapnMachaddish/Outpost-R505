using Content.Shared.Alert;
using Content.Shared.FixedPoint;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceProtogen.Pair;

/// <summary>A body that can pair with one friend, who agrees first, and feel how that friend is.</summary>
[RegisterComponent, Access(typeof(WGPairedFriendSystem))]
public sealed partial class WGPairedFriendComponent : Component
{
    /// <summary>The alert that asks someone to pair.</summary>
    [DataField]
    public ProtoId<AlertPrototype> Ask = "WGPairAsk";

    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(20);

    /// <summary>What its owner feels, by how the friend is. All of them share one place on the screen.</summary>
    [DataField]
    public Dictionary<WGFriendState, ProtoId<AlertPrototype>> Alerts = new()
    {
        [WGFriendState.Lost] = "WGPairedLost",
        [WGFriendState.Well] = "WGPairedWell",
        [WGFriendState.Hurt] = "WGPairedHurt",
        [WGFriendState.Down] = "WGPairedDown",
    };

    [DataField]
    public ProtoId<AlertCategoryPrototype> Category = "WGPairedFriend";

    /// <summary>How long a player waits after one pairing before the next.</summary>
    [DataField]
    public TimeSpan Wait = TimeSpan.FromMinutes(15);

    /// <summary>How far the link reaches, in tiles, on the same ship or ground.</summary>
    [DataField]
    public float Range = 40f;

    /// <summary>The damage from which a friend feels hurt.</summary>
    [DataField]
    public FixedPoint2 HurtAt = 25;

    /// <summary>How long the shock lasts when the friend goes down, and how fast its owner still is.</summary>
    [DataField]
    public TimeSpan ShockTime = TimeSpan.FromSeconds(3);

    [DataField]
    public float ShockSpeed = 0.5f;

    /// <summary>How long an EMP on either of the two breaks the link.</summary>
    [DataField]
    public TimeSpan BreakTime = TimeSpan.FromMinutes(2);

    [ViewVariables]
    public WGPairing? Pairing;

    [ViewVariables]
    public WGFriendState State;

    [ViewVariables]
    public TimeSpan BrokenUntil;

    [ViewVariables]
    public TimeSpan ShockUntil;
}

/// <summary>The two players of a pairing, the friend's body and the name it went by when they agreed.</summary>
public readonly record struct WGPairing(NetUserId Owner, NetUserId User, EntityUid Friend, string Name);

/// <summary>How a friend is, as roughly as it is ever told.</summary>
public enum WGFriendState : byte
{
    None,

    /// <summary>Too far off, cloaked, or cut off by an EMP.</summary>
    Lost,
    Well,
    Hurt,
    Down,
}

/// <summary>A body whose player agreed to be someone's paired friend.</summary>
[RegisterComponent, Access(typeof(WGPairedFriendSystem))]
public sealed partial class WGPairedToComponent : Component
{
    /// <summary>Who feels for this body, with the name each went by at the time.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, string> Owners = new();
}
