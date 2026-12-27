using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceIpc;

/// <summary>One sector of the screen wheel and the faces behind it. A face in no group can't be put up by hand.</summary>
[Prototype("wgIpcScreenGroup")]
public sealed partial class WGIpcScreenGroupPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField]
    public int Order;

    [DataField(required: true)]
    public List<ProtoId<MarkingPrototype>> Screens = new();
}
