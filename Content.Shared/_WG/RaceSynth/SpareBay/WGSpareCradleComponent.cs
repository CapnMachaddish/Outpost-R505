using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSynth.SpareBay;

/// <summary>A mount for one cyborg module that takes the place of the brick in a Synth's spare slot.</summary>
[RegisterComponent]
public sealed partial class WGSpareCradleComponent : Component
{
    /// <summary>The item slot that holds the module.</summary>
    [DataField]
    public string SlotId = "wg_spare_module";

    /// <summary>Every module that fits. Anything not named here is refused, so a new one never slips in.</summary>
    [DataField(required: true)]
    public HashSet<EntProtoId> Modules = new();

    /// <summary>Charge the unfolded tools draw from the power cell each second, on top of the chassis's own.</summary>
    [DataField]
    public float DrawRate = 1f;

    /// <summary>How long it takes to pull or seat a module in someone else's chassis.</summary>
    [DataField]
    public TimeSpan WorkTime = TimeSpan.FromSeconds(2);

    /// <summary>Working on your own chassis takes this much longer.</summary>
    [DataField]
    public float SelfMultiplier = 2f;

    /// <summary>How long an EMP keeps the tools folded in.</summary>
    [DataField]
    public TimeSpan EmpLock = TimeSpan.FromSeconds(30);

    /// <summary>How long a shove that knocks the tools back in keeps them there.</summary>
    [DataField]
    public TimeSpan DisarmLock = TimeSpan.FromSeconds(3);

    [DataField]
    public EntProtoId ActionId = "WGActionSpareTools";

    [DataField]
    public SoundSpecifier FoldSound = new SoundPathSpecifier("/Audio/Items/ratchet.ogg");

    [DataField]
    public SoundSpecifier SeatSound = new SoundPathSpecifier("/Audio/Items/crowbar.ogg");
}

/// <summary>On a Synth's body while a cradle sits in its spare slot.</summary>
[RegisterComponent]
public sealed partial class WGSpareBayComponent : Component
{
    [ViewVariables]
    public EntityUid Cradle;

    /// <summary>The action that folds the tools out and in; there while a module is seated.</summary>
    [ViewVariables]
    public EntityUid? Action;

    /// <summary>The tools stay in until then.</summary>
    [ViewVariables]
    public TimeSpan LockedUntil;
}

/// <summary>On a Synth's body while the module's tools are out on extra hands.</summary>
[RegisterComponent]
public sealed partial class WGSpareToolsOutComponent : Component
{
    /// <summary>The module the tools go back to.</summary>
    [ViewVariables]
    public EntityUid Module;

    /// <summary>Each extra hand, by name, and the tool in it.</summary>
    [ViewVariables]
    public Dictionary<string, EntityUid> Hands = new();

    [ViewVariables]
    public TimeSpan NextDraw;

    /// <summary>A tool left its hand some other way, so the hand has to go.</summary>
    [ViewVariables]
    public bool Stale;

    /// <summary>The tools are on their way in.</summary>
    [ViewVariables]
    public bool Folding;
}

/// <summary>A tool that belongs to a module that has been in a Synth. It is worth nothing apart from its module.</summary>
[RegisterComponent]
public sealed partial class WGSpareToolComponent : Component;

/// <summary>The Synth's own action: fold the module's tools out or in.</summary>
public sealed partial class WGSpareToolsActionEvent : InstantActionEvent;

/// <summary>Seating a module in an open bay.</summary>
[Serializable, NetSerializable]
public sealed partial class WGSpareSeatDoAfterEvent : SimpleDoAfterEvent
{
    /// <summary>The cradle the work began on. Another one put in meanwhile takes work of its own.</summary>
    [DataField]
    public NetEntity Cradle;
}

/// <summary>Pulling the module out of an open bay.</summary>
[Serializable, NetSerializable]
public sealed partial class WGSparePullDoAfterEvent : SimpleDoAfterEvent
{
    /// <summary>The cradle and the module the work began on.</summary>
    [DataField]
    public NetEntity Cradle;

    [DataField]
    public NetEntity Module;
}