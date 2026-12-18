using Content.Server.Lathe.Components;
using Content.Shared.Temperature;

namespace Content.Server.Lathe;

public sealed partial class LatheSystem
{
    /// <summary>Less gas than this round a lathe, in moles, counts as none.</summary>
    private const float WgVacuumMoles = 0.1f;

    /// <summary>Records the air the heat check has just read from <see cref="_environments"/>.</summary>
    private void WgNoteAir(LatheHeatProducingComponent heat, float temperature)
    {
        var moles = 0f;
        foreach (var air in _environments)
            moles += air.TotalMoles;

        heat.WgNoAir = moles < WgVacuumMoles;
        heat.WgAirTemperature = temperature;
    }

    /// <summary>Why a lathe that makes heat has stopped: no air to take it, or air already too warm.</summary>
    private string WgHeatReason(LatheHeatProducingComponent heat)
    {
        if (heat.WgNoAir)
            return Loc.GetString("wg-lathe-heat-no-air");

        return Loc.GetString("wg-lathe-heat-too-hot",
            ("temperature", MathF.Round(TemperatureHelpers.KelvinToCelsius(heat.WgAirTemperature))),
            ("limit", MathF.Round(TemperatureHelpers.KelvinToCelsius(heat.TemperatureCap ?? 0f))));
    }
}
