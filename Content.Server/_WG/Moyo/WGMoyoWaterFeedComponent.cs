using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Moyo;

/// <summary>
/// A suit's life support: the abyssal hardsuit's and the cold suit's. The hardsuit's lets out only the heat its wearer
/// has over normal. On a Moyo whose internals draw on a tank of water vapour either tops up the wearer's thirst and
/// keeps the wearer cool, for as long as the vapour lasts. Driven by WGMoyoWaterFeedSystem.
/// </summary>
[RegisterComponent, Access(typeof(WGMoyoWaterFeedSystem))]
public sealed partial class WGMoyoWaterFeedComponent : Component
{
    /// <summary>The inventory slot the suit works from.</summary>
    [DataField]
    public string Slot = "outerClothing";

    /// <summary>A body wearing more than one runs only the one with the highest priority.</summary>
    [DataField]
    public int Priority;

    /// <summary>
    /// Whether the suit insulates: it lets out only the heat over normal and, while the water flows, keeps outside heat
    /// out. A suit that holds no pressure lets heat out freely and takes heat coming in into its water instead, from
    /// the same <see cref="CoolingWatts"/> as its cooling, so air hot enough overwhelms it.
    /// </summary>
    [DataField]
    public bool Insulates = true;

    /// <summary>
    /// Thirst a mole of water vapour gives. A mole of water is 18 u, and a unit drunk is worth 8 thirst (Water's
    /// SatiateThirst gives 4 a metabolism tick, at the default 0.5 u a tick).
    /// </summary>
    [DataField]
    public float ThirstPerMole = 144f;

    /// <summary>The most thirst it gives a second, enough to outrun a sealed membrane's drain.</summary>
    [DataField]
    public float ThirstPerSecond = 2f;

    /// <summary>The share of outside heat that gets in while the water cools the suit: the basic hardsuit and helmet's.</summary>
    [DataField]
    public float CooledHeatShare = 0.001f;

    /// <summary>The share of the body's heat that leaks out once the body is no warmer than normal.</summary>
    [DataField]
    public float ColdLeakShare = 0.001f;

    /// <summary>
    /// Kelvin over normal the water cools the body down to: under the vent's own line, and where the body's regulation
    /// still carries nearly all of its heat, so in cool air the water does nothing.
    /// </summary>
    [DataField]
    public float CoolAbove = 1f;

    /// <summary>The most heat the water takes, out of the body or on its way in, in joules a second.</summary>
    [DataField]
    public float CoolingWatts = 6000f;

    /// <summary>Moles of vapour a kilojoule of cooling uses: the vent's 0.2 thirst a kilojoule, at ThirstPerMole.</summary>
    [DataField]
    public float MolesPerKilojoule = 0.0014f;

    /// <summary>Seconds for the water to close about two thirds of an overheated core's gap to the skin.</summary>
    [DataField]
    public float CoreCoolSeconds = 10f;

    /// <summary>Time between feeds.</summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(1);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextFeed;

    /// <summary>The water was flowing at the last feed. The popups come when this changes.</summary>
    [ViewVariables]
    public bool Flowing;

    /// <summary>Joules of cooling the water has left until the next feed.</summary>
    [ViewVariables]
    public float Budget;
}
