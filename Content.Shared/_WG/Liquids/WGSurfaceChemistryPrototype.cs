using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Liquids;

/// <summary>Surface behaviour keyed by existing reagent IDs, independent of ingestion chemistry.</summary>
[Prototype("wgSurfaceChemistry")]
public sealed partial class WGSurfaceChemistryPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;

    /// <summary>Reagents without a profile keep their normal touch reaction and a washable tint.</summary>
    [DataField(required: true)] public Dictionary<ProtoId<ReagentPrototype>, WGSurfaceProfile> Reagents = new();

    /// <summary>Explicit corrosion targets for fixtures without material data.</summary>
    [DataField] public HashSet<EntProtoId> Susceptible = new();

    /// <summary>Relative etching rates for ordinary fixtures. Resistant laminates protect the entire assembly.</summary>
    [DataField] public Dictionary<string, float> Corrosion = new();
}

/// <summary>Optional behaviour while a reagent remains on an exposed surface.</summary>
[DataDefinition]
public sealed partial class WGSurfaceProfile
{
    [DataField] public WGFinish Finish;

    /// <summary>Additional caustic damage per unit over a complete exposure.</summary>
    [DataField] public float Residual;

    /// <summary>Traction while the soles are wet.</summary>
    [DataField] public float Friction = 1f;

    /// <summary>Walking and sprinting speed while the soles are sticky.</summary>
    [DataField] public float Speed = 1f;

    /// <summary>Fuel per unit on flammable surfaces lacking a native touch reaction.</summary>
    [DataField] public float Fuel;

    /// <summary>Heat per unit of ignited residue on susceptible structures.</summary>
    [DataField] public float Incendiary;
}
