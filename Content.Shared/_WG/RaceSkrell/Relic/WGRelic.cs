using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSkrell.Relic;

/// <summary>
/// A plain feeling a sealed part of an artifact gives a Skrell, and the effects that feel like that. Every effect belongs to
/// one, so that a feeling never says which effect it is.
/// </summary>
[Prototype("wgRelicNature")]
public sealed partial class WGRelicNaturePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>What the Skrell feels.</summary>
    [DataField(required: true)]
    public LocId Feeling;

    [DataField(required: true)]
    public List<EntProtoId> Effects = new();
}

/// <summary>On a part of an artifact that a Skrell's mind helped to open. It is worth less research.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGSkrellOpenedNodeComponent : Component
{
    /// <summary>The share of its research that is left.</summary>
    public const float ResearchShare = 0.75f;
}

/// <summary>A Skrell listened to one part of an artifact, or answered its lock.</summary>
[Serializable, NetSerializable]
public sealed partial class WGSkrellRelicDoAfterEvent : DoAfterEvent
{
    [DataField]
    public NetEntity Node;

    /// <summary>Whether it answers the lock. Otherwise it only listens.</summary>
    [DataField]
    public bool Answer;

    private WGSkrellRelicDoAfterEvent()
    {
    }

    public WGSkrellRelicDoAfterEvent(NetEntity node, bool answer)
    {
        Node = node;
        Answer = answer;
    }

    public override DoAfterEvent Clone() => this;
}
