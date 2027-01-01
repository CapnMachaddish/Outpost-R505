using Robust.Shared.GameStates;

namespace Content.Shared._WG.Liquids;

/// <summary>
/// Swimming that depends on the temperature of the water touching the body, set by <c>WGSwimThermalSystem</c> on the
/// server from the same reading the swimmer's own examine shows. It stacks with <see cref="WGSwimAffinityComponent"/>,
/// fins, armour and towing, and the usual cap at land speed still applies. Water kept off by a pressure suit with a
/// pressure helmet, as for heat exchange, leaves the swimmer at 1.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGSwimThermalComponent : Component
{
    /// <summary>Water temperature in degrees Celsius to swimming speed multiplier, joined by straight lines and held flat past either end.</summary>
    [DataField(required: true)]
    public Dictionary<float, float> Speed = new();

    /// <summary>Water temperature in degrees Celsius to swimming stamina multiplier, read the same way. Empty leaves stamina alone.</summary>
    [DataField]
    public Dictionary<float, float> Effort = new();

    /// <summary>Self-examine line while the water speeds the swimmer up, or null for none.</summary>
    [DataField]
    public LocId? FasterText;

    /// <summary>Self-examine line while the water slows the swimmer down, or null for none.</summary>
    [DataField]
    public LocId? SlowerText;

    /// <summary>Speed multiplier from the last water the body swam in. It stays after leaving the water and applies only while swimming.</summary>
    [DataField, AutoNetworkedField]
    public float CurrentSpeed = 1f;

    /// <summary>Stamina multiplier from the last water the body swam in.</summary>
    [DataField, AutoNetworkedField]
    public float CurrentEffort = 1f;
}

/// <summary>Reads the curves of a <see cref="WGSwimThermalComponent"/>.</summary>
public static class WGSwimThermal
{
    /// <summary>Read a temperature curve: straight lines between its points, flat past the coldest and warmest.</summary>
    public static float Evaluate(Dictionary<float, float> curve, float celsius)
    {
        if (curve.Count == 0)
            return 1f;

        float? lowT = null, lowV = null, highT = null, highV = null;
        foreach (var (t, v) in curve)
        {
            if (t <= celsius && (lowT == null || t > lowT))
                (lowT, lowV) = (t, v);
            if (t >= celsius && (highT == null || t < highT))
                (highT, highV) = (t, v);
        }

        if (lowT == null)
            return highV!.Value;
        if (highT == null)
            return lowV!.Value;
        if (highT.Value <= lowT.Value)
            return lowV!.Value;

        var share = (celsius - lowT.Value) / (highT.Value - lowT.Value);
        return lowV!.Value + (highV!.Value - lowV.Value) * share;
    }
}
