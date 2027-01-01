using Content.Client._WG.FontAwesome;
using Content.Shared._WG.Augments;

namespace Content.Client._WG.Augments.UI;

/// <summary>The wheel of the Tapetum eyes' night vision: an eye in each tint, and a crossed-out one for off.</summary>
public sealed class WGPhosphorWheel : WGAugmentWheel
{
    private const int IconSize = 24;

    public WGPhosphorWheel(WGThermalTintsComponent eyes)
    {
        for (var i = 0; i < eyes.Phosphors.Count; i++)
        {
            var icon = WGFontAwesome.Label("eye", IconSize);
            icon.FontColorOverride = eyes.Phosphors[i];
            var name = i < eyes.PhosphorNames.Count ? Loc.GetString(eyes.PhosphorNames[i]) : string.Empty;
            AddOption(i, name, eyes.Index == i, icon);
        }

        AddOption(-1, Loc.GetString("wg-augment-phosphor-off"), eyes.Index < 0, WGFontAwesome.Label("eye-slash", IconSize));
    }
}
