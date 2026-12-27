using Content.Client._WG.Augments.UI;
using Content.Client._WG.FontAwesome;

namespace Content.Client._WG.ShipBody;

/// <summary>One wheel of a ship's gestures: the groups, or the gestures of one.</summary>
public sealed class WGShipBodyWheel : WGAugmentWheel
{
    private const int IconSize = 24;

    public WGShipBodyWheel(IEnumerable<(string Icon, string Name, bool InUse)> options)
    {
        var index = 0;
        foreach (var (icon, name, inUse) in options)
        {
            AddOption(index++, name, inUse, WGFontAwesome.Label(icon, IconSize));
        }
    }
}
