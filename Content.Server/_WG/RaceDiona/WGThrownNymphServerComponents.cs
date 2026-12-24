using Content.Shared._WG.RaceDiona;
using Content.Shared.Item;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDiona;

/// <summary>Can pluck a nymph off itself and throw it.</summary>
[RegisterComponent, Access(typeof(WGThrownNymphSystem))]
public sealed partial class WGNymphThrowerComponent : Component
{
    [DataField]
    public TimeSpan PluckTime = TimeSpan.FromSeconds(1);

    /// <summary>How far it can be thrown and still do as it was told, in tiles.</summary>
    [DataField]
    public float Range = 6f;

    /// <summary>How near to where it lands a thing has to lie to be fetched.</summary>
    [DataField]
    public float Reach = 1f;

    /// <summary>The largest loose thing, and the largest hat, that it runs off with.</summary>
    [DataField]
    public ProtoId<ItemSizePrototype> MaxSize = "Small";

    [DataField]
    public ProtoId<ItemSizePrototype> MaxHat = "Normal";

    /// <summary>How long after a trick a nymph does nothing but walk home.</summary>
    [DataField]
    public TimeSpan TrickWait = TimeSpan.FromMinutes(1);

    [DataField]
    public TimeSpan ClingTime = TimeSpan.FromSeconds(15);

    /// <summary>How long nobody can set a nymph on the same person again.</summary>
    [DataField]
    public TimeSpan ClingWait = TimeSpan.FromMinutes(3);

    [DataField]
    public float ClingSlowdown = 0.25f;

    /// <summary>How long it looks for the way home before it sits down and waits.</summary>
    [DataField]
    public TimeSpan WalkTime = TimeSpan.FromMinutes(2);

    /// <summary>The nymph that was plucked last, until it is home, dead or gone.</summary>
    [ViewVariables]
    public EntityUid? Plucked;

    [ViewVariables]
    public TimeSpan NextTrick;
}

/// <summary>A nymph someone has in their hand or their bag. The animal is inside, whole, and gets out where this lands.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGThrownNymphSystem))]
public sealed partial class WGHeldNymphComponent : Component
{
    public const string Container = "wg-held-nymph";

    [ViewVariables]
    public EntityUid Nymph;

    [ViewVariables]
    public EntityUid Diona;

    [ViewVariables]
    public WGNymphOrder Order;

    /// <summary>Set while it flies: who threw it, from where, and the person it hit.</summary>
    [ViewVariables]
    public bool Thrown;

    [ViewVariables]
    public EntityUid? Thrower;

    /// <summary>On the ship or the ground it was thrown from, so that a ship under way doesn't add to the throw.</summary>
    [ViewVariables]
    public EntityCoordinates From;

    [ViewVariables]
    public EntityUid? Hit;

    /// <summary>When it counts as landed even if it still slides.</summary>
    [ViewVariables]
    public TimeSpan? SettledBy;

    [ViewVariables]
    public TimeSpan NextPet;
}

/// <summary>A nymph on its way back to its Diona, with or without something in its mouth.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGThrownNymphSystem))]
public sealed partial class WGNymphErrandComponent : Component
{
    [ViewVariables]
    public EntityUid Diona;

    [ViewVariables]
    public WGNymphOrder Order;

    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>Someone a nymph clung to not long ago, whom no other can cling to yet.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGThrownNymphSystem))]
public sealed partial class WGClingWaitComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;
}