using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Moyo;

/// <summary>
/// Water poured or sprayed on the bare membrane soaks in and cools the body: first aid from anyone with a bucket. Worth
/// half of what drinking it is, never past Okay and never colder than just over normal. Driven by WGMoyoDouseSystem.
/// </summary>
[RegisterComponent]
public sealed partial class WGMoyoDouseComponent : Component
{
    [DataField]
    public ProtoId<ReagentPrototype> Reagent = "Water";

    /// <summary>Thirst a unit gives: half of the 8 a unit drunk is worth (WGMoyoWaterFeedComponent.ThirstPerMole).</summary>
    [DataField]
    public float ThirstPerUnit = 4f;

    /// <summary>Joules of skin heat a unit takes. A full splash is 20 units, about seven kelvin.</summary>
    [DataField]
    public float JoulesPerUnit = 1000f;

    /// <summary>Units that close about two thirds of an overheated core's gap to the skin.</summary>
    [DataField]
    public float CoreUnits = 10f;

    /// <summary>Kelvin over normal the water cools the body down to, as a suit's water does.</summary>
    [DataField]
    public float CoolAbove = 1f;

    /// <summary>
    /// The most units the membrane takes in at once, and how many a second it is ready for again. A shower counts its
    /// spray twice and a vapour touches everyone it passes, so without this either would be worth more than a drink.
    /// </summary>
    [DataField]
    public float MostUnits = 40f;

    [DataField]
    public float UnitsPerSecond = 2f;

    /// <summary>Time between two popups about the water.</summary>
    [DataField]
    public TimeSpan PopupDelay = TimeSpan.FromSeconds(5);

    /// <summary>Units taken in lately that the membrane has not made room for yet, as of <see cref="LastSoak"/>.</summary>
    [ViewVariables]
    public float Soaked;

    [ViewVariables]
    public TimeSpan LastSoak;

    [ViewVariables]
    public TimeSpan NextPopup;
}