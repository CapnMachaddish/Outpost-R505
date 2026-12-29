using Content.Shared._Mono.Company;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.CoreUpload;

/// <summary>An AI core that a machine person can move their mind into while nobody is in it. On the core prototypes.</summary>
[RegisterComponent]
public sealed partial class WGCoreHostComponent : Component
{
    /// <summary>The faction whose people alone may move in, or null for a core that takes anyone its ship does.</summary>
    [DataField]
    public ProtoId<CompanyPrototype>? Company;

    /// <summary>Takes nobody. For a core that inherits this from one that does.</summary>
    [DataField]
    public bool Barred;

    /// <summary>How long moving in takes, beside the core.</summary>
    [DataField]
    public TimeSpan MoveTime = TimeSpan.FromSeconds(10);

    /// <summary>How long going back takes.</summary>
    [DataField]
    public TimeSpan ReturnTime = TimeSpan.FromSeconds(10);

    [DataField]
    public EntProtoId ActionId = "WGActionReturnToBody";
}

/// <summary>
/// A body whose mind can move into an AI core even when it is flesh. A synthetic body of any species can without it. On the
/// prototypes of the machine species.
/// </summary>
[RegisterComponent]
public sealed partial class WGCoreMoverComponent : Component;

/// <summary>On the brain of an AI core while a mind in it speaks on the encryption keys of the body it left, for its player's own channel list.</summary>
[RegisterComponent, UnsavedComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGCoreKeysComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public HashSet<string> Channels = new();

    /// <summary>Nobody else learns which keys a body holds.</summary>
    public override bool SendOnlyToOwner => true;
}

/// <summary>An AI goes back into the body its mind came from.</summary>
public sealed partial class WGReturnToBodyActionEvent : InstantActionEvent;

/// <summary>Moving into the core beside the body.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCoreMoveDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Going back from the core into the body.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCoreReturnDoAfterEvent : SimpleDoAfterEvent;
