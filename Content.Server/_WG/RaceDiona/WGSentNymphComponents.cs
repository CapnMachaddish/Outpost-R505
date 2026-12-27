using Content.Shared._WG.RaceDiona;
using Content.Shared.Damage;
using Content.Shared.Item;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDiona;

/// <summary>Can let one of its nymphs climb down, and see, hear and speak through it.</summary>
[RegisterComponent, Access(typeof(WGSentNymphSystem))]
public sealed partial class WGNymphSenderComponent : Component
{
    [DataField]
    public EntProtoId Nymph = "WGSentNymph";

    [DataField]
    public EntProtoId LookAction = "WGActionShutEyes";

    [ViewVariables]
    public EntityUid? LookActionEntity;

    [DataField]
    public TimeSpan SendTime = TimeSpan.FromSeconds(10);

    /// <summary>How far away the nymph can be, on the same map or the same world, and still be looked through.</summary>
    [DataField]
    public float Range = 150f;

    /// <summary>How long after a hit it can't look away again.</summary>
    [DataField]
    public TimeSpan HurtWait = TimeSpan.FromSeconds(10);

    [DataField]
    public TimeSpan LossStun = TimeSpan.FromSeconds(5);

    /// <summary>How long a lost nymph takes to grow again, counted in bright light only.</summary>
    [DataField]
    public TimeSpan RegrowTime = TimeSpan.FromMinutes(20);

    [DataField]
    public TimeSpan RegrowInterval = TimeSpan.FromSeconds(10);

    /// <summary>What tires a body without its lungs, and by how much more.</summary>
    [DataField]
    public float NoLungsStamina = 2f;

    /// <summary>The nymph that is out, if one is, and which it is.</summary>
    [ViewVariables]
    public EntityUid? Out;

    [ViewVariables]
    public WGNymphPart OutPart;

    /// <summary>Lost nymphs, and how far each has grown back.</summary>
    [ViewVariables]
    public Dictionary<WGNymphPart, TimeSpan> Regrowing = new();

    /// <summary>How badly hurt a nymph was when it climbed back in. It is no better for a while.</summary>
    [ViewVariables]
    public Dictionary<WGNymphPart, (DamageSpecifier Damage, TimeSpan Until)> Hurt = new();

    [ViewVariables]
    public TimeSpan NextRegrow;

    [ViewVariables]
    public TimeSpan LastHit = TimeSpan.MinValue;
}

/// <summary>A nymph its Diona sent out. It is that Diona's stomach or lungs, and there is no other.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGSentNymphSystem))]
public sealed partial class WGSentNymphComponent : Component
{
    public const string Mouth = "wg-nymph-mouth";

    [DataField]
    public EntProtoId ReturnAction = "WGActionOpenEyes";

    [DataField]
    public EntProtoId DropAction = "WGActionNymphDrop";

    /// <summary>The largest thing it can carry.</summary>
    [DataField]
    public ProtoId<ItemSizePrototype> MaxSize = "Small";

    /// <summary>How often it chirps while someone looks through it.</summary>
    [DataField]
    public TimeSpan ChirpTime = TimeSpan.FromMinutes(1);

    /// <summary>What is left of one that is killed.</summary>
    [DataField]
    public EntProtoId Remains = "MaterialWoodPlank1";

    [ViewVariables]
    public EntityUid Body;

    [ViewVariables]
    public TimeSpan NextChirp;
}

/// <summary>A Diona's body standing with its eyes shut, while its player is in the nymph.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGSentNymphSystem))]
public sealed partial class WGNymphAwayComponent : Component
{
    [ViewVariables]
    public EntityUid Nymph;

    [ViewVariables]
    public EntityUid Mind;
}
