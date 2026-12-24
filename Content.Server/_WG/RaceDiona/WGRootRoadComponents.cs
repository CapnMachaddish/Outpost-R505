using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDiona;

/// <summary>Can plant cuttings of itself on a world, and go from one grown tree to another under the ground.</summary>
[RegisterComponent, Access(typeof(WGRootRoadSystem))]
public sealed partial class WGRootRoadComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionPlantCutting";

    [ViewVariables]
    public EntityUid? ActionEntity;

    [DataField]
    public EntProtoId Cutting = "WGRootCutting";

    /// <summary>How many trees and cuttings a player has at once, on every world together.</summary>
    [DataField]
    public int MaxTrees = 4;

    [DataField]
    public TimeSpan PlantTime = TimeSpan.FromSeconds(10);

    [DataField]
    public FixedPoint2 SapCost = 30;

    [DataField]
    public float SapFloor = 0.4f;

    /// <summary>Twenty units of water, as much thirst as they quench.</summary>
    [DataField]
    public float ThirstCost = 80f;

    [DataField]
    public float ThirstFloor = 150f;

    /// <summary>How far a cutting keeps from any ship, and from any site that was on the world before.</summary>
    [DataField]
    public float ShipDistance = 8f;

    [DataField]
    public int SiteDistance = 8;

    [DataField]
    public TimeSpan SinkTime = TimeSpan.FromSeconds(15);

    [DataField]
    public TimeSpan RiseTime = TimeSpan.FromSeconds(5);

    /// <summary>How long after a hurt the ground stays shut to it, and how long the road rests after each use.</summary>
    [DataField]
    public TimeSpan HurtWait = TimeSpan.FromSeconds(30);

    [DataField]
    public TimeSpan RestTime = TimeSpan.FromMinutes(3);

    [DataField]
    public SoundSpecifier Creak = new SoundPathSpecifier("/Audio/Effects/tree_fell.ogg", AudioParams.Default.WithVolume(-4f));

    [ViewVariables]
    public TimeSpan LastHurt = TimeSpan.MinValue;
}

/// <summary>A cutting, or the tree it grew into, and whose road it is on.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGRootRoadSystem))]
public sealed partial class WGRoadTreeComponent : Component
{
    /// <summary>What a cutting grows into, and how long it takes. A grown tree has nothing here.</summary>
    [DataField]
    public EntProtoId? GrowsInto;

    [DataField]
    public TimeSpan GrowTime = TimeSpan.FromMinutes(10);

    /// <summary>How long a knocked tree listens, how near, and how long before it can be knocked on again.</summary>
    [DataField]
    public TimeSpan ListenTime = TimeSpan.FromSeconds(15);

    [DataField]
    public float ListenRange = 2.5f;

    [DataField]
    public SoundSpecifier KnockSound = new SoundPathSpecifier("/Audio/Effects/chop.ogg", AudioParams.Default.WithVolume(-8f));

    /// <summary>The player it belongs to, or the body if nobody plays it.</summary>
    [ViewVariables]
    public NetUserId? Player;

    [ViewVariables]
    public EntityUid Planter;

    /// <summary>Its place among its owner's trees, from 1.</summary>
    [ViewVariables]
    public int Number;

    [ViewVariables]
    public TimeSpan GrownAt;

    [ViewVariables]
    public TimeSpan ListensUntil;

    /// <summary>Who knocked last, the only one it listens to.</summary>
    [ViewVariables]
    public EntityUid Knocker;
}

/// <summary>A Diona on its way. Its player watches the far tree, which wakes the ground there before it comes up.</summary>
[RegisterComponent, Access(typeof(WGRootRoadSystem))]
public sealed partial class WGRootTravellerComponent : Component
{
    [ViewVariables]
    public EntityUid To;

    [ViewVariables]
    public ICommonSession? Session;
}
