using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceDwarf;

/// <summary>A small thing a dwarf can hammer out at a forge.</summary>
[Prototype("wgForgeGood")]
public sealed partial class WGForgeGoodPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>What is made. It has to be worth less than the metal, and no weapon, armour or ammunition.</summary>
    [DataField(required: true)]
    public EntProtoId Result;

    [DataField(required: true)]
    public ProtoId<StackPrototype> Metal;

    /// <summary>The metal's name in the menu.</summary>
    [DataField(required: true)]
    public LocId MetalName;

    /// <summary>Sheets or ingots each piece takes. Even, since a botched piece gives half of them back.</summary>
    [DataField]
    public int Amount = 2;
}
