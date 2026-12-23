using Content.Shared.Chemistry.Reagent;
using Content.Shared.Nutrition;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceVulpkanin;

/// <summary>What a smell does to the reading a nose gets.</summary>
public enum WGSmellRole : byte
{
    /// <summary>Named, if it is the strongest there.</summary>
    Plain,

    /// <summary>Named like a plain one, and hides anything wrong under it.</summary>
    Cover,

    /// <summary>Never named: something is wrong under the main smell.</summary>
    Wrong,

    /// <summary>Makes the nose sneeze and stop working for a while.</summary>
    Harsh,
}

/// <summary>One smell a nose can tell apart, and the reagents that have it.</summary>
[Prototype("wgSmell")]
public sealed partial class WGSmellPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>How it finishes "It smells ...".</summary>
    [DataField(required: true)]
    public LocId Line;

    [DataField]
    public WGSmellRole Role = WGSmellRole.Plain;

    /// <summary>Reagents with this smell. A reagent named here ignores every group and flavor.</summary>
    [DataField]
    public List<ProtoId<ReagentPrototype>> Reagents = new();

    /// <summary>Reagent groups with this smell, tried before flavors.</summary>
    [DataField]
    public List<string> Groups = new();

    /// <summary>Flavors with this smell.</summary>
    [DataField]
    public List<ProtoId<FlavorPrototype>> Flavors = new();
}
