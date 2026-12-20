using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Warmth;

/// <summary>
/// What a body feels of the temperature around it: the air on its own tile, how warm its body is, how wet it is and
/// whether the cold or heat is warning it yet. Server-written each second; its owner's client reads it for the HUD,
/// the screen effect and the slowdown.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGWarmthComponent : Component
{
    // Not owner-only: dirtying an owner-only component leaves every other viewer an empty entity state, which PVS
    // reports as an error. Only players' bodies are dirtied (WGWarmthSystem), so other mobs send nothing.

    /// <summary>The air temperature on the body's own tile in whole degrees Celsius; null in vacuum.</summary>
    [DataField, AutoNetworkedField]
    public int? HereCelsius;

    [DataField, AutoNetworkedField]
    public WGBodyFeel Feel = WGBodyFeel.Comfortable;

    /// <summary>Which warning signs are showing, if any.</summary>
    [DataField, AutoNetworkedField]
    public WGWarmthStrain Strain = WGWarmthStrain.None;

    /// <summary>How strong the warning signs are, 0 at the warning line and 1 at the line where harm starts.</summary>
    [DataField, AutoNetworkedField]
    public float Severity;

    /// <summary>How soaked the body and its clothes are, from 0 dry to 1 drenched.</summary>
    [DataField, AutoNetworkedField]
    public float Wetness;

    /// <summary>Rain and snow have soaked the body through.</summary>
    public bool Soaked => Wetness >= 0.6f;

    /// <summary>Where the body sits between the cold harm line (0) and the heat harm line (100), in 5% steps.</summary>
    [DataField, AutoNetworkedField]
    public byte Gauge = 50;

    /// <summary>Whether the body is warming or cooling, for the HUD gauge's arrow.</summary>
    [DataField, AutoNetworkedField]
    public WGWarmthTrend Trend;

    /// <summary>Whether a lit fire or another active radiant heater reaches the body.</summary>
    [DataField, AutoNetworkedField]
    public bool NearWarmth;

    /// <summary>The first warning as the cold closes in, and the signs the body is shown now and then after it.</summary>
    [DataField]
    public LocId ColdStart = "wg-warmth-cold-start";

    [DataField]
    public List<LocId> ColdSigns = new() { "wg-warmth-cold-sign-1", "wg-warmth-cold-sign-2", "wg-warmth-cold-sign-3" };

    /// <summary>The same for the heat. A species that does not sweat gives its own (the Moyo).</summary>
    [DataField]
    public LocId HeatStart = "wg-warmth-heat-start";

    [DataField]
    public List<LocId> HeatSigns = new() { "wg-warmth-heat-sign-1", "wg-warmth-heat-sign-2", "wg-warmth-heat-sign-3" };

    /// <summary>What others see of the body as the heat closes in. Takes <c>$target</c>.</summary>
    [DataField]
    public LocId SweatOthers = "wg-warmth-sweat-others";

    /// <summary>
    /// For a body that cooks in its own heat (the Moyo): what clothing letting through less than
    /// <see cref="OwnHeatBelow"/> of its heat says on examine to it, in place of the heat lines. Null for none.
    /// </summary>
    [DataField]
    public LocId? OwnHeatTrapped;

    /// <summary>The share of the body's heat clothing must let through to escape <see cref="OwnHeatTrapped"/>.</summary>
    [DataField]
    public float OwnHeatBelow = 0.5f;

    /// <summary>The share of the way to harm from the cold, as the last body feel read it.</summary>
    [ViewVariables]
    public float ColdShare;

    /// <summary>The share of the way to harm from the heat, as the last body feel read it.</summary>
    [ViewVariables]
    public float HeatShare;

    /// <summary>The gauge's raw value last second and its smoothed change per second.</summary>
    [ViewVariables]
    public float LastGauge = float.NaN;

    [ViewVariables]
    public float GaugeRate;

    /// <summary>The extra heat the wind takes off the body on an open tile, as a multiplier; 1 out of the wind.</summary>
    [ViewVariables]
    public float WindChill = 1f;

    /// <summary>When the next shiver or sweat message may show.</summary>
    [ViewVariables]
    public TimeSpan NextSign;

    /// <summary>When the next visible shiver or sweat may show to others.</summary>
    [ViewVariables]
    public TimeSpan NextVisibleSign;
}

/// <summary>How warm a body feels, from its real body temperature.</summary>
[Serializable, NetSerializable]
public enum WGBodyFeel : byte
{
    Freezing,
    Cold,
    Chilly,
    Comfortable,
    Warm,
    Hot,
    Overheating,
}

/// <summary>Which way a body's temperature is heading.</summary>
[Serializable, NetSerializable]
public enum WGWarmthTrend : byte
{
    Steady,
    Warming,
    Cooling,
}

/// <summary>Which warning signs a body shows before the cold or heat harms it.</summary>
[Serializable, NetSerializable]
public enum WGWarmthStrain : byte
{
    None,
    Cold,
    Hot,
}
