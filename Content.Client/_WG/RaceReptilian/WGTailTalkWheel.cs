using Content.Client._WG.Augments.UI;
using Content.Client._WG.FontAwesome;
using Content.Shared._WG.RaceReptilian;

namespace Content.Client._WG.RaceReptilian;

/// <summary>The wheel of patterns a lizard can thump with its tail.</summary>
public sealed class WGTailTalkWheel : WGAugmentWheel
{
    private const int IconSize = 24;

    public WGTailTalkWheel()
    {
        foreach (var pattern in Enum.GetValues<WGTailThump>())
        {
            var (icon, colour) = Look(pattern);
            var label = WGFontAwesome.Label(icon, IconSize);
            label.FontColorOverride = colour;
            AddOption((int) pattern, Loc.GetString(WGTailTalkComponent.PatternName(pattern)), false, label);
        }
    }

    private static (string Icon, Color Colour) Look(WGTailThump pattern) => pattern switch
    {
        WGTailThump.ComeHere => ("arrows-to-dot", Color.FromHex("#9fd3e0")),
        WGTailThump.Danger => ("triangle-exclamation", Color.FromHex("#ffa040")),
        WGTailThump.Quiet => ("volume-xmark", Color.FromHex("#c8c8c8")),
        WGTailThump.AllWell => ("circle-check", Color.FromHex("#8fd694")),
        _ => ("life-ring", Color.FromHex("#ff5a5a")),
    };
}
