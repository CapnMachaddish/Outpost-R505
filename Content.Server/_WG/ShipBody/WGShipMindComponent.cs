using System.Numerics;
using Content.Shared._WG.ShipBody;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.ShipBody;

/// <summary>On a ship with a mind in it: what the server keeps about its body. Not saved.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGShipMindComponent : Component
{
    /// <summary>The AI, or the body plugged into the helm. Null while nobody is the ship.</summary>
    [ViewVariables]
    public EntityUid? Being;

    /// <summary>Whether that is a plugged-in body, which has only a few of an AI's gestures and no breath.</summary>
    [ViewVariables]
    public bool Linked;

    /// <summary>The AI's core and where it stands, known even after it is destroyed.</summary>
    [ViewVariables]
    public EntityUid? Core;

    [ViewVariables]
    public Vector2 CorePlace;

    /// <summary>The player who last woke the ship, and when they were last there.</summary>
    [ViewVariables]
    public NetUserId? User;

    [ViewVariables]
    public TimeSpan LastThere;

    /// <summary>Whether the ship has yet to fall asleep after its mind left.</summary>
    [ViewVariables]
    public bool StillAwake;

    /// <summary>When the ship's mind last did anything, and where it looked then.</summary>
    [ViewVariables]
    public TimeSpan LastActive;

    [ViewVariables]
    public Vector2 LastView;

    public readonly WGGestureBudget Budget = new();

    /// <summary>When each gesture can be made again.</summary>
    public readonly Dictionary<ProtoId<WGShipGesturePrototype>, TimeSpan> Next = new();

    /// <summary>When the last few warnings were given.</summary>
    public readonly List<TimeSpan> Warnings = new();

    /// <summary>The last gesture made, when, and how many times in a row.</summary>
    [ViewVariables]
    public ProtoId<WGShipGesturePrototype>? Last;

    [ViewVariables]
    public TimeSpan LastTime;

    [ViewVariables]
    public int InARow;

    /// <summary>When the mood ends.</summary>
    [ViewVariables]
    public TimeSpan MoodEnd;

    /// <summary>How often each person was singled out lately, and until when they are left alone.</summary>
    public readonly Dictionary<EntityUid, WGSingledOut> SingledOut = new();

    /// <summary>Shushed rooms: their tiles, their parts and until when.</summary>
    public readonly List<WGShushedRoom> Shushed = new();

    /// <summary>What was sent and may still be playing, so that a shush can end it.</summary>
    public readonly List<WGRunningGesture> Playing = new();

    /// <summary>
    /// A lamp that was lit when last looked. After none was: whether a door has light and which consoles do, and when to look again.
    /// </summary>
    [ViewVariables]
    public EntityUid? LitLamp;

    [ViewVariables]
    public bool DarkStrips;

    public List<NetEntity> DarkScreens = new();

    [ViewVariables]
    public TimeSpan NextLampLook;

    /// <summary>Until when the whole ship is shushed.</summary>
    [ViewVariables]
    public TimeSpan ShushedUntil;

    /// <summary>The last rhythm knocked on the ship, and where.</summary>
    public readonly List<TimeSpan> Knocks = new();

    [ViewVariables]
    public Vector2 KnockPlace;

    /// <summary>When it was last hit.</summary>
    [ViewVariables]
    public TimeSpan LastHit = TimeSpan.MinValue;

    [ViewVariables]
    public TimeSpan NextFlinch;

    [ViewVariables]
    public TimeSpan NextGoosebumps;

    [ViewVariables]
    public TimeSpan NextFever;

    /// <summary>Since when at least three people have shared a room, and a tile of that room.</summary>
    [ViewVariables]
    public TimeSpan? TogetherSince;

    [ViewVariables]
    public Vector2i TogetherAt;
}

public sealed class WGSingledOut
{
    public readonly List<TimeSpan> Times = new();
    public TimeSpan ImmuneUntil;
}

public sealed record WGShushedRoom(HashSet<Vector2i> Tiles, List<NetEntity> Parts, TimeSpan Until);

/// <summary>A gesture clients may still be playing: where it is (null for one of the whole hull), what and whom it is about, and until when
/// at the latest.</summary>
public sealed record WGRunningGesture(int Id, bool Warning, bool Outside, Vector2? Place, EntityUid? Target, EntityUid? Person, TimeSpan Until);

/// <summary>How an attempt at a gesture ended.</summary>
public enum WGGestureResult : byte
{
    Done,
    Unknown,
    Disabled,

    /// <summary>Whoever asks is no ship's mind now.</summary>
    NoBody,

    /// <summary>Only an AI can make it.</summary>
    OnlyAi,

    /// <summary>The view is on another ship or out in space.</summary>
    Elsewhere,

    NoTarget,
    NoPerson,
    Unseen,
    TooSoon,
    Shushed,
    LeaveThemBe,
    NoKnock,
    NotDocked,
}
