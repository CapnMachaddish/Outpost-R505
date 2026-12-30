using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDiona;

/// <summary>Can let its vines run over a room, and keeps count of them.</summary>
[RegisterComponent, Access(typeof(WGRoomSystem))]
public sealed partial class WGRoomMakerComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionBecomeRoom";

    [ViewVariables]
    public EntityUid? ActionEntity;

    [DataField]
    public EntProtoId Vine = "WGRoomVine";

    [DataField]
    public int MaxVines = 40;

    [DataField]
    public float Radius = 5f;

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>What each tile costs, and what pulling it in gives back.</summary>
    [DataField]
    public FixedPoint2 SapPerVine = 1;

    [DataField]
    public float SapFloor = 0.4f;

    [DataField]
    public TimeSpan PullInTime = TimeSpan.FromSeconds(10);

    [DataField]
    public TimeSpan HurtWait = TimeSpan.FromSeconds(30);

    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(20);

    /// <summary>How many hits on the body make all of it wither.</summary>
    [DataField]
    public int MaxHits = 3;

    [DataField]
    public HashSet<string> WeedKillers = ["WeedKiller", "PlantBGone"];

    [DataField]
    public SoundSpecifier Rustle = new SoundPathSpecifier("/Audio/Effects/rustle1.ogg", AudioParams.Default.WithVolume(-6f));

    [ViewVariables]
    public TimeSpan LastHurt = TimeSpan.MinValue;

    [ViewVariables]
    public EntityUid? Asked;

    /// <summary>The vines that are out, and those the weed killer has reached.</summary>
    [ViewVariables]
    public Dictionary<Vector2i, EntityUid> Vines = new();

    [ViewVariables]
    public HashSet<Vector2i> Poisoned = new();

    /// <summary>How many it has let out in all. What is cut doesn't grow back.</summary>
    [ViewVariables]
    public int Grown;

    [ViewVariables]
    public int Hits;

    [ViewVariables]
    public EntityCoordinates Where;

    [ViewVariables]
    public Vector2i Middle;

    [ViewVariables]
    public TimeSpan NextStep;

    [ViewVariables]
    public TimeSpan NextFeel;

    [ViewVariables]
    public TimeSpan NextPat;
}

/// <summary>A tile of someone's vines.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGRoomSystem))]
public sealed partial class WGRoomVineComponent : Component
{
    [ViewVariables]
    public EntityUid Diona;

    [ViewVariables]
    public Vector2i Tile;
}
