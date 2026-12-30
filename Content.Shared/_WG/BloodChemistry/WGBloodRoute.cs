using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Nutrition.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.BloodChemistry;

/// <summary>A natural condition under which a body regenerates its blood. Data only; the server evaluates it.</summary>
[ImplicitDataDefinitionForInheritors]
public abstract partial class WGBloodRoute
{
    /// <summary>Blood added per bloodstream update while the condition holds.</summary>
    [DataField]
    public FixedPoint2 Amount = 0.5;
}

/// <summary>
/// A condition a body of the listed species must meet for its chemistry's natural routes to run. Only the
/// condition's test is used; its amount is ignored and nothing is spent.
/// </summary>
[DataDefinition]
public sealed partial class WGBloodSpeciesRequirement
{
    [DataField(required: true)]
    public List<ProtoId<SpeciesPrototype>> Species = new();

    [DataField(required: true)]
    public WGBloodRoute Condition = default!;
}

/// <summary>
/// The body is fed at or above a hunger threshold, and spends hunger on each update that adds blood. The default is
/// a full stomach: a mob spawns at Okay, and a route that held there would raise everyone's regeneration.
/// </summary>
public sealed partial class WGBloodRouteFed : WGBloodRoute
{
    [DataField]
    public HungerThreshold Threshold = HungerThreshold.Overfed;

    /// <summary>Hunger spent per update that adds blood, on the 0 to 200 hunger scale.</summary>
    [DataField]
    public float Cost = 0.15f;
}

/// <summary>
/// The body is hydrated at or above a thirst threshold, and spends thirst on each update that adds blood. The default
/// is fully hydrated, above the Okay a mob spawns at.
/// </summary>
public sealed partial class WGBloodRouteHydrated : WGBloodRoute
{
    [DataField]
    public ThirstThreshold Threshold = ThirstThreshold.OverHydrated;

    /// <summary>Thirst spent per update that adds blood, on the 0 to 600 thirst scale.</summary>
    [DataField]
    public float Cost = 0.5f;
}

/// <summary>The body holds at least an amount of the listed reagents, in its bloodstream or its stomachs. Nothing is consumed.</summary>
public sealed partial class WGBloodRouteDiet : WGBloodRoute
{
    [DataField(required: true)]
    public List<ProtoId<ReagentPrototype>> Reagents = new();

    [DataField]
    public FixedPoint2 Min = 0.1;
}

/// <summary>The body stands in light: under a daylit open sky, or with point-light exposure at or above a minimum.</summary>
public sealed partial class WGBloodRouteLight : WGBloodRoute
{
    /// <summary>Light exposure on the shadekin scale. One light tube right overhead gives 0.8.</summary>
    [DataField]
    public float Min = 0.8f;
}

/// <summary>The body stands in the dark: not under a daylit open sky, and point-light exposure below a maximum.</summary>
public sealed partial class WGBloodRouteDark : WGBloodRoute
{
    /// <summary>Light exposure on the shadekin scale. A shadekin itself has to be in its Dark band, which ends at 0.4.</summary>
    [DataField]
    public float Max = 0.8f;
}

/// <summary>The body's temperature lies within the bounds that are set, in Kelvin.</summary>
public sealed partial class WGBloodRouteTemperature : WGBloodRoute
{
    [DataField]
    public float? Min;

    [DataField]
    public float? Max;
}

/// <summary>The body currently receives radiation, and at least this many rads per second when a minimum is set.</summary>
public sealed partial class WGBloodRouteRadiation : WGBloodRoute
{
    [DataField]
    public float Min;

    /// <summary>Whether a dose in rads per second meets the condition: any at all, and the minimum when one is set.</summary>
    public bool Holds(float rads) => rads > 0f && rads >= Min;
}

/// <summary>The body is asleep.</summary>
public sealed partial class WGBloodRouteSleep : WGBloodRoute;

/// <summary>The body is buckled to something or lying down.</summary>
public sealed partial class WGBloodRouteRest : WGBloodRoute;
