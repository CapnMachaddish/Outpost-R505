using System.Numerics;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Billiards;

/// <summary>A billiards table. On a table built from several pieces, the game lives on the root piece.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true, fieldDeltas: true)]
[AutoGenerateComponentPause]
public sealed partial class WGBilliardsTableComponent : Component
{
    /// <summary>The table is built from several of these side by side, which share one game.</summary>
    [DataField]
    public bool MultiTile;

    /// <summary>How far from any piece of a multi-piece table a player may stand.</summary>
    [DataField]
    public float Range = 2f;

    /// <summary>
    /// On a table without its own balls art, where its sprite's felt is, in tiles from the sprite's centre. The client
    /// draws the balls there.
    /// </summary>
    [DataField]
    public Box2? Felt;

    /// <summary>
    /// On a multi-piece table, the rail on the left and bottom of the felt, in tiles in from the edges of all its
    /// pieces. Set, the client draws the balls there.
    /// </summary>
    [DataField]
    public Vector2? FeltInsetMin;

    /// <summary>The rail on the right and top of a multi-piece table's felt, in tiles in from its edges.</summary>
    [DataField]
    public Vector2 FeltInsetMax;

    /// <summary>The felt's long side runs up the sprite rather than across it.</summary>
    [DataField]
    public bool FeltUpright;

    [DataField, AutoNetworkedField]
    public BilliardsMode Mode = BilliardsMode.Unselected;

    [DataField, AutoNetworkedField]
    public List<BilliardsBall> Balls = new();

    [ViewVariables, AutoNetworkedField]
    public List<BilliardsPlayer> Players = new();

    /// <summary>Scores of players who left this rack, given back if they rejoin it.</summary>
    [ViewVariables, AutoNetworkedField]
    public Dictionary<NetEntity, int> LeftScores = new();

    /// <summary>In Solids &amp; Stripes, whether each player who left this rack had solids.</summary>
    [ViewVariables, AutoNetworkedField]
    public Dictionary<NetEntity, bool> LeftGroups = new();

    /// <summary>The finished rack's winner as they stood at the end, kept if they leave their seat.</summary>
    [ViewVariables, AutoNetworkedField]
    public BilliardsPlayer? Champion;

    [DataField, AutoNetworkedField]
    public int Turn;

    [DataField, AutoNetworkedField]
    public bool BallInHand;

    [DataField, AutoNetworkedField]
    public int SolidsPlayer = -1;

    [DataField, AutoNetworkedField]
    public bool Finished;

    [DataField, AutoNetworkedField]
    public int Winner = -1;

    [DataField, AutoNetworkedField]
    public EntityUid? Aimer;

    [DataField, AutoNetworkedField]
    public Vector2 AimDirection = Vector2.UnitX;

    [DataField, AutoNetworkedField]
    public float AimPower;

    [DataField, AutoNetworkedField]
    public int Shots;

    [DataField, AutoNetworkedField]
    public Vector2 ShotVelocity;

    /// <summary>
    /// Jolts of the grid in this shot, in table space, each landing some seconds into it. Empty for a normal shot; any
    /// jolt makes the shot settle as nobody's.
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<BilliardsJolt> Jolts = new();

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField, AutoNetworkedField]
    public TimeSpan? ShotStart;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField, AutoNetworkedField]
    public TimeSpan? ShotEnd;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField, AutoNetworkedField]
    public TimeSpan LastActivity;

    /// <summary>How long a table sits untouched before anyone may start a new game on it.</summary>
    [DataField]
    public TimeSpan IdleReset = TimeSpan.FromMinutes(2);

    [DataField]
    public bool AwaitingBreak;

    [DataField]
    public int KillerLives = 3;

    /// <summary>A player whose turn it is and who is further than this can be skipped.</summary>
    [DataField]
    public float AbsentRange = 4f;

    [DataField]
    public SoundSpecifier StrikeSound = new SoundCollectionSpecifier("Dice");

    [DataField]
    public SoundSpecifier ContactSound = new SoundCollectionSpecifier("Dice");
}

/// <summary>A billiards cue. One must be in hand to play.</summary>
[RegisterComponent]
public sealed partial class WGBilliardsCueComponent : Component;
