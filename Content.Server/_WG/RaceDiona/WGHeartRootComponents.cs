using Content.Shared.Maps;
using Content.Shared.Whitelist;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDiona;

/// <summary>Can plant a heart root in a ship.</summary>
[RegisterComponent, Access(typeof(WGHeartRootSystem))]
public sealed partial class WGHeartPlanterComponent : Component
{
    [DataField]
    public EntProtoId Heart = "WGHeartRoot";

    [DataField]
    public TimeSpan PlantTime = TimeSpan.FromSeconds(10);

    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(30);
}

/// <summary>Waits for a ship's owner to say whether a heart root may be planted there.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGHeartRootSystem))]
public sealed partial class WGHeartAskerComponent : Component
{
    [ViewVariables]
    public EntityUid Ship;
}

/// <summary>What a heart root knows of one tile its wood runs under. Times are seconds, so a saved ship keeps them.</summary>
[DataDefinition]
public sealed partial class WGRootTile
{
    /// <summary>Whether a wall stood here when it was last whole.</summary>
    [DataField]
    public bool Wall;

    /// <summary>How long until it can heal after a hit, and how far the healing is.</summary>
    [DataField]
    public float Quiet;

    [DataField]
    public float Work;

    [DataField]
    public bool Lit;
}

/// <summary>
/// The heart of the living wood in a ship. Everything it covers is in here, and one timer runs all of it: a paused heart
/// stands still, and goes on from there.
/// </summary>
[RegisterComponent, Access(typeof(WGHeartRootSystem))]
public sealed partial class WGHeartRootComponent : Component
{
    [DataField]
    public EntProtoId Mat = "WGRootMat";

    [DataField]
    public EntProtoId Wall = "WGRootWall";

    [DataField]
    public ProtoId<ContentTileDefinition> Floor = "WGFloorRoot";

    [DataField]
    public int MaxTiles = 80;

    [DataField]
    public float SpreadTime = 45f;

    [DataField]
    public float FloorTime = 40f;

    [DataField]
    public float WallTime = 90f;

    /// <summary>How long a hit keeps its tile from healing.</summary>
    [DataField]
    public float HitWait = 30f;

    [DataField]
    public string Tank = "tank";

    /// <summary>Units of water in ten minutes, and the share of its tiles that need light.</summary>
    [DataField]
    public float Water = 20f;

    [DataField]
    public float LightShare = 1f / 3f;

    /// <summary>How long it only stands still for want of either, before it dies back a tile at a time.</summary>
    [DataField]
    public float DryTime = 600f;

    [DataField]
    public float DieBackTime = 45f;

    /// <summary>How much stale breath a lit tile turns into air in a minute, in moles.</summary>
    [DataField]
    public float Air = 0.02f;

    /// <summary>What it can be fed, and how much each piece mends of it and of every mat.</summary>
    [DataField]
    public EntityWhitelist? Scraps;

    [DataField]
    public float ScrapHeal = 15f;

    [DataField]
    public Dictionary<Vector2i, WGRootTile> Tiles = new();

    /// <summary>Where it was cut back, and doesn't go again until it is led there.</summary>
    [DataField]
    public HashSet<Vector2i> KeptOut = new();

    /// <summary>The tile it was last led to.</summary>
    [DataField]
    public Vector2i? Goal;

    [DataField]
    public float Spread;

    [DataField]
    public float Dry;

    [DataField]
    public float DieBack;

    /// <summary>Whether it had what it needs at the last look.</summary>
    [ViewVariables]
    public bool Thrives = true;

    [ViewVariables]
    public NetUserId? Player;

    [ViewVariables]
    public EntityUid Planter;

    /// <summary>Which twelfth of its tiles is looked at next for light, air and walls.</summary>
    [ViewVariables]
    public int Turn;

    [ViewVariables]
    public TimeSpan NextStep;

    [ViewVariables]
    public TimeSpan NextAlarm;
}

/// <summary>Living wood under a tile.</summary>
[RegisterComponent, Access(typeof(WGHeartRootSystem))]
public sealed partial class WGRootMatComponent : Component;

/// <summary>A wall that stands over a heart root, which feels when it is hurt.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGHeartRootSystem))]
public sealed partial class WGRootHeldWallComponent : Component
{
    [ViewVariables]
    public Vector2i Tile;
}

/// <summary>A grid with a heart root's wood in it.</summary>
[RegisterComponent, Access(typeof(WGHeartRootSystem))]
public sealed partial class WGRootedShipComponent : Component
{
    /// <summary>The hearts in it, which report here themselves.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Hearts = new();

    /// <summary>Tiles whose wood is dying, and how many seconds each has left.</summary>
    [DataField]
    public Dictionary<Vector2i, float> Withering = new();
}
