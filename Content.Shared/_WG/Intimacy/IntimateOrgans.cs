using Content.Shared.Actions;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Intimacy;

/// <summary>A picked organ that private interactions are done with.</summary>
[RegisterComponent]
public sealed partial class WGIntimateOrganComponent : Component
{
    [DataField(required: true)]
    public InteractionOrgan Kind;
}

/// <summary>An ovipositor, at the groin or in a tail. One whose host is a tail is always in it.</summary>
[RegisterComponent]
public sealed partial class WGOvipositorComponent : Component
{
    /// <summary>The setting of the organ option that puts one in the torso at the tip of a drawn tail.</summary>
    [DataField]
    public string Setting = "ovipositor";

    [DataField]
    public bool InTail;
}

/// <summary>A gland that doses a partner with an aphrodisiac.</summary>
[RegisterComponent]
public sealed partial class WGDoseGlandComponent : Component
{
    /// <summary>The setting of the organ option that picks the reagent.</summary>
    [DataField]
    public string Setting = "aphrodisiac";

    [DataField]
    public ProtoId<ReagentPrototype> Reagent = "WGRoseglow";

    /// <summary>Units in a dose, as much as a tablet holds.</summary>
    [DataField]
    public float Units = 4f;

    /// <summary>The most doses it holds.</summary>
    [DataField]
    public int Capacity = 3;

    [DataField]
    public TimeSpan RefillInterval = TimeSpan.FromMinutes(2);

    [DataField]
    public EntProtoId Action = "WGActionDose";

    [DataField]
    public EntityUid? ActionEntity;

    /// <summary>How long the action takes, in which the other can step away.</summary>
    [DataField]
    public TimeSpan Windup = TimeSpan.FromSeconds(2);

    [DataField]
    public float Range = 1.5f;

    [ViewVariables]
    public int Doses;

    /// <summary>When it has made the next dose; unused while it is full.</summary>
    [ViewVariables]
    public TimeSpan NextDose;
}

/// <summary>A gland that lets out pheromones for a while, which arouse those nearby who opted in.</summary>
[RegisterComponent]
public sealed partial class WGPheromoneGlandComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionReleasePheromones";

    [DataField]
    public EntityUid? ActionEntity;

    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(30);

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(5);

    [DataField]
    public float Range = 2f;

    /// <summary>Arousal it adds at each interval.</summary>
    [DataField]
    public int Gain = 3;

    /// <summary>The arousal it stops at; the rest takes more than a scent.</summary>
    [DataField]
    public int Limit = 50;

    /// <summary>When the scent fades; null while there is none.</summary>
    [ViewVariables]
    public TimeSpan? Until;

    [ViewVariables]
    public TimeSpan NextPulse;

    /// <summary>Who was told of this scent already.</summary>
    [ViewVariables]
    public readonly HashSet<EntityUid> Noticed = new();
}

public sealed partial class WGReleasePheromonesActionEvent : InstantActionEvent;

/// <summary>Doses somebody from an aphrodisiac gland.</summary>
public sealed partial class WGDoseActionEvent : EntityTargetActionEvent;

[Serializable, NetSerializable]
public sealed partial class WGDoseDoAfterEvent : SimpleDoAfterEvent;
