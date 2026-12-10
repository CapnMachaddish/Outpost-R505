using Content.Shared.Chemistry.Reagent;
using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.BloodChemistry;

/// <summary>
/// What a blood does to something that drinks it: how much of it fills, whether it satiates, and the boon and cost a
/// living donor's blood of this kind gives. Every chemistry's blood reagent belongs to exactly one meal.
/// </summary>
[Prototype("wgBloodMeal")]
public sealed partial class WGBloodMealPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The blood reagents this meal covers; no two meals share one.</summary>
    [DataField]
    public List<ProtoId<ReagentPrototype>> Reagents = new();

    /// <summary>Share of the volume drunk that reaches the drinker's pool; negative for a blood that costs blood.</summary>
    [DataField]
    public float Fill = 1f;

    /// <summary>
    /// Whether it fills thin, at the drinker's thin share, when it comes from anywhere but a living donor's veins:
    /// bottled, bagged, injected, dripped or cooked.
    /// </summary>
    [DataField]
    public bool Thin = true;

    /// <summary>Share of the drinker's maximum pool this blood can fill to, or null for no cap.</summary>
    [DataField]
    public float? Cap;

    /// <summary>Nausea added per feed; outside a living donor, a share of it by how much of a bite was taken in.</summary>
    [DataField]
    public float Nausea;

    /// <summary>Whether a living donor's blood of this kind gives satiation.</summary>
    [DataField]
    public bool Satiates;

    /// <summary>Whether it can't be drunk at all: the bite is declined and a cup is vomited.</summary>
    [DataField]
    public bool Refused;

    /// <summary>
    /// Whether its reagent only counts as blood from a living donor's veins: swallowed or infused, it is an ordinary
    /// reagent, not a blood meal. For a "blood" that is a common ingredient, such as sugar.
    /// </summary>
    [DataField]
    public bool DonorOnly;

    /// <summary>The line the drinker reads.</summary>
    [DataField]
    public LocId? Taste;

    /// <summary>Short name of the boon, for alerts and the guidebook.</summary>
    [DataField]
    public LocId? BoonName;

    /// <summary>Short name of the cost, for alerts and the guidebook.</summary>
    [DataField]
    public LocId? CostName;

    /// <summary>Effects applied once a second while the boon lasts.</summary>
    [DataField(serverOnly: true)]
    public List<EntityEffect> Boon = new();

    /// <summary>Effects applied once a second while the cost lasts.</summary>
    [DataField(serverOnly: true)]
    public List<EntityEffect> Cost = new();

    /// <summary>Components added while the boon lasts; one the drinker already has is left alone.</summary>
    [DataField]
    public ComponentRegistry BoonComponents = new();

    /// <summary>Components added while the cost lasts; one the drinker already has is left alone.</summary>
    [DataField]
    public ComponentRegistry CostComponents = new();

    /// <summary>Effects applied on every intake by any route, with the volume drunk as the reagent quantity.</summary>
    [DataField(serverOnly: true)]
    public List<EntityEffect> Always = new();

    /// <summary>The longest the boon lasts, whatever the caller asks for; null for no limit.</summary>
    [DataField]
    public TimeSpan? MaxBoon;

    /// <summary>Whether the cost starts when the boon ends, as a crash after a rush, instead of alongside it.</summary>
    [DataField]
    public bool CostFollowsBoon;

    /// <summary>Whether the meal has a boon to start.</summary>
    public bool HasBoon => Boon.Count > 0 || BoonComponents.Count > 0;

    /// <summary>Whether the meal has a cost to start.</summary>
    public bool HasCost => Cost.Count > 0 || CostComponents.Count > 0;
}
