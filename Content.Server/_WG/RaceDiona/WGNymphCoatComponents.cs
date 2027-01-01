using Content.Shared.Damage;
using Content.Shared.Item;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDiona;

/// <summary>A head nymph that can get into a long coat with two others.</summary>
[RegisterComponent, Access(typeof(WGNymphCoatSystem))]
public sealed partial class WGCoatWearerComponent : Component
{
    /// <summary>Coats long enough for three, with everything made from them.</summary>
    [DataField]
    public List<EntProtoId> Coats = new();

    [DataField]
    public EntProtoId Body = "WGNymphCoat";

    [DataField]
    public EntProtoId Action = "WGActionWearCoat";

    [ViewVariables]
    public EntityUid? ActionEntity;

    [DataField]
    public TimeSpan WearTime = TimeSpan.FromSeconds(5);

    /// <summary>How far off the other two may be, in tiles.</summary>
    [DataField]
    public float Reach = 2f;

    /// <summary>How long another player has to say yes, and how long that yes is good for.</summary>
    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(15);

    [DataField]
    public TimeSpan AgreeTime = TimeSpan.FromSeconds(30);

    /// <summary>Until then a second press goes ahead without whoever hasn't answered.</summary>
    [ViewVariables]
    public TimeSpan AskedUntil;

    [ViewVariables]
    public EntityUid Coat;

    /// <summary>Nymphs whose player said yes: that player, and until when.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, (NetUserId? Player, TimeSpan Until)> Agreed = new();
}

/// <summary>Three nymphs in a coat, who walk about as one. The nymphs are inside, whole.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGNymphCoatSystem))]
public sealed partial class WGNymphCoatComponent : Component
{
    public const string Inside = "wg-coat-nymphs";
    public const string Sleeve = "wg-coat-sleeve";
    public const string CoatSlot = "outerClothing";
    public const string HatSlot = "head";

    [DataField]
    public EntProtoId LeaveAction = "WGActionLeaveCoat";

    [DataField]
    public EntProtoId LegsAction = "WGActionOpenLegs";

    /// <summary>The largest thing the one hand can hold.</summary>
    [DataField]
    public ProtoId<ItemSizePrototype> MaxSize = "Normal";

    [DataField]
    public ProtoId<ItemSizePrototype> MaxHat = "Normal";

    [DataField]
    public TimeSpan OpenTime = TimeSpan.FromSeconds(3);

    [DataField]
    public TimeSpan Daze = TimeSpan.FromSeconds(3);

    /// <summary>From the head down.</summary>
    [ViewVariables]
    public List<EntityUid> Nymphs = new();

    [ViewVariables]
    public EntityUid Coat;

    /// <summary>The mind of the head, which only visits: it never leaves its nymph.</summary>
    [ViewVariables]
    public EntityUid Mind;

    /// <summary>What hit it since the last tick, which the three share.</summary>
    [ViewVariables]
    public DamageSpecifier Hurt = new();

    /// <summary>Whether it comes down in the next tick, and whether that hurts their heads.</summary>
    [ViewVariables]
    public bool Falling;

    [ViewVariables]
    public bool Dazed;

    /// <summary>Set once it has come apart. There is nothing in it any more.</summary>
    [ViewVariables]
    public bool Apart;
}

/// <summary>Where in the coat a nymph is.</summary>
public enum WGCoatPlace : byte
{
    Head,
    Middle,
    Legs,
}

/// <summary>A nymph in a coat with two others.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGNymphCoatSystem))]
public sealed partial class WGInCoatComponent : Component
{
    [ViewVariables]
    public EntityUid Body;

    [ViewVariables]
    public WGCoatPlace Place;

    /// <summary>The chirp that a nymph without a head has for a voice, which it gets back afterwards.</summary>
    [ViewVariables]
    public string? Accent;

    /// <summary>Whether ghosts were let in. They leave when the coat does.</summary>
    [ViewVariables]
    public bool Open;

    [ViewVariables]
    public EntityUid? LeaveActionEntity;
}

/// <summary>A nymph that waits beside the head instead of wandering off, while the head gets the coat on.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGNymphCoatSystem))]
public sealed partial class WGWaitingForCoatComponent : Component
{
    [ViewVariables]
    public EntityUid Head;

    /// <summary>When it stops waiting, whatever became of the head.</summary>
    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>A coat with nymphs in it, and so no room in its pockets.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGWornByNymphsComponent : Component;

/// <summary>Raised on whoever a health analyzer is held against, before it reads them. Set another target to have that one read.</summary>
[ByRefEvent]
public record struct WGScanTargetEvent(EntityUid Target);