using System.Numerics;
using Content.Shared._WG.Tether;
using Content.Shared.Alert;
using Content.Shared.Whitelist;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceArachnid.Dragline;

/// <summary>Spins a line of silk from a hull to itself, one at a time.</summary>
[RegisterComponent, Access(typeof(WGDraglineSystem))]
public sealed partial class WGDraglineComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionDragline";

    [DataField]
    public EntityUid? ActionEntity;

    [DataField]
    public EntProtoId ReelAction = "WGActionReelDragline";

    [DataField]
    public EntProtoId DropAction = "WGActionDropDragline";

    [DataField]
    public EntProtoId Anchor = "WGDraglineAnchor";

    [DataField]
    public ProtoId<RopeTypePrototype> RopeType = "WGDragline";

    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGDraglineClip";

    [DataField]
    public int SilkCost = 8;

    [DataField]
    public TimeSpan FixTime = TimeSpan.FromSeconds(4);

    [DataField]
    public TimeSpan ClipTime = TimeSpan.FromSeconds(4);

    /// <summary>How long someone awake has to agree to be clipped on.</summary>
    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(15);

    /// <summary>How far the line lets its spinner float, in tiles.</summary>
    [DataField]
    public float Length = 15f;

    /// <summary>How far behind its spinner a clipped load trails.</summary>
    [DataField]
    public float ClipLength = 2f;

    /// <summary>How fast the line draws anyone, relative to the hull. It never makes them faster than this.</summary>
    [DataField]
    public float ReelSpeed = 2f;

    /// <summary>How hard it pulls at most. A hull that speeds off faster parts the line.</summary>
    [DataField]
    public float Pull = 10f;

    /// <summary>What can be clipped on besides people.</summary>
    [DataField]
    public EntityWhitelist Loads = new();

    /// <summary>What can't, whatever else it is.</summary>
    [DataField]
    public EntityWhitelist NoLoads = new();

    /// <summary>The hull and tile the line is being fixed to.</summary>
    [ViewVariables]
    public (EntityUid Grid, Vector2i Tile)? Fixing;
}

/// <summary>A line that is out. It lies on its spinner, and the line goes when this does.</summary>
[RegisterComponent, Access(typeof(WGDraglineSystem))]
public sealed partial class WGDraglineHolderComponent : Component
{
    [ViewVariables]
    public EntityUid Anchor;

    [ViewVariables]
    public EntityUid Rope;

    /// <summary>The map it was fixed on. A jump takes everyone off it.</summary>
    [ViewVariables]
    public EntityUid? Map;

    [ViewVariables]
    public NetUserId? Player;

    /// <summary>Who or what is clipped on, and the short line to it.</summary>
    [ViewVariables]
    public EntityUid? Load;

    [ViewVariables]
    public EntityUid? Strand;

    [ViewVariables]
    public NetUserId? LoadPlayer;

    /// <summary>When the load is next searched for anyone who climbed into it.</summary>
    [ViewVariables]
    public TimeSpan NextSearch;

    /// <summary>The last one asked to be clipped on.</summary>
    [ViewVariables]
    public EntityUid? Asked;

    /// <summary>Who or what is being clipped on now, and whether they said yes to this one clip.</summary>
    [ViewVariables]
    public EntityUid? Clipping;

    [ViewVariables]
    public bool ClipAgreed;

    /// <summary>Where the target was, as seen from the spinner, when the clipping began.</summary>
    [ViewVariables]
    public Vector2 ClipOffset;

    [ViewVariables]
    public bool Reeling;

    /// <summary>The least there was left to reel in, and when that was.</summary>
    [ViewVariables]
    public float Left;

    [ViewVariables]
    public TimeSpan LeftAt;

    [ViewVariables]
    public EntityUid? ReelActionEntity;

    [ViewVariables]
    public EntityUid? DropActionEntity;
}

/// <summary>Anything a dragline is tied to: the hull end, the spinner and the load. No other rope can be tied on.</summary>
[RegisterComponent, Access(typeof(WGDraglineSystem))]
public sealed partial class WGDraglineEndComponent : Component;
