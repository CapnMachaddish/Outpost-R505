using Content.Shared.Actions;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>
/// A gland that makes what its owner picked. By itself it gives what its WGInnateOrgan grants, silk; one that makes a
/// liquid gives none of that and fills a tank instead, which its owner empties into a container.
/// </summary>
[RegisterComponent]
public sealed partial class WGProducerGlandComponent : Component
{
    /// <summary>The setting of the option that picks the product.</summary>
    [DataField]
    public string Setting = "product";

    /// <summary>The products that are liquids, by the setting's option.</summary>
    [DataField]
    public Dictionary<string, ProtoId<ReagentPrototype>> Liquids = new();

    /// <summary>The liquid it makes; null while it makes silk.</summary>
    [DataField]
    public ProtoId<ReagentPrototype>? Reagent;

    /// <summary>The solution on the gland that holds the liquid.</summary>
    [DataField]
    public string Solution = "product";

    [DataField]
    public TimeSpan RefillInterval = TimeSpan.FromSeconds(20);

    /// <summary>Units made at each interval.</summary>
    [DataField]
    public FixedPoint2 RefillAmount = 2;

    /// <summary>Hunger spent on each interval that makes some. More than eating it gives back.</summary>
    [DataField]
    public float RefillHunger = 3f;

    [DataField]
    public TimeSpan FillTime = TimeSpan.FromSeconds(3);

    [DataField]
    public EntProtoId Action = "WGActionFillContainer";

    [DataField]
    public EntityUid? ActionEntity;

    [DataField]
    public SoundSpecifier FillSound = new SoundPathSpecifier("/Audio/Effects/Fluids/slosh.ogg");

    [ViewVariables]
    public TimeSpan NextRefill;
}

/// <summary>Raised on a gland to empty it into the container its owner holds.</summary>
public sealed partial class WGFillContainerActionEvent : InstantActionEvent;

[Serializable, NetSerializable]
public sealed partial class WGFillContainerDoAfterEvent : SimpleDoAfterEvent;
