using Content.Client._WG.Augments.UI;
using Content.Client._WG.FontAwesome;
using Content.Shared._WG.RaceIpc;

namespace Content.Client._WG.RaceIpc;

/// <summary>The wheel of gauges a machine can read out.</summary>
public sealed class WGMachineReadingWheel : WGAugmentWheel
{
    private const int IconSize = 24;

    /// <param name="chassis">Whether the body is a machine's, with a charge and faults of its own.</param>
    public WGMachineReadingWheel(bool chassis)
    {
        foreach (var gauge in Enum.GetValues<WGReadingGauge>())
        {
            if (!chassis && gauge is WGReadingGauge.Charge or WGReadingGauge.Fault)
                continue;

            var (icon, name, colour) = Look(gauge);
            var label = WGFontAwesome.Label(icon, IconSize);
            label.FontColorOverride = colour;
            AddOption((int) gauge, Loc.GetString(name), false, label);
        }
    }

    private static (string Icon, LocId Name, Color Colour) Look(WGReadingGauge gauge) => gauge switch
    {
        WGReadingGauge.Air => ("wind", "wg-ipc-reading-gauge-air", Color.FromHex("#9fd3e0")),
        WGReadingGauge.Radiation => ("radiation", "wg-ipc-reading-gauge-radiation", Color.FromHex("#d6e04a")),
        WGReadingGauge.Charge => ("battery-half", "wg-ipc-reading-gauge-charge", Color.FromHex("#8fd694")),
        _ => ("triangle-exclamation", "wg-ipc-reading-gauge-fault", Color.FromHex("#ffa040")),
    };
}
