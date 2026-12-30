using Content.Client._WG.Augments.UI;
using Content.Client._WG.FontAwesome;
using Content.Shared._WG.RaceProtogen.Visor;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.RaceProtogen;

/// <summary>The wheel of moods a visor can hold. The option after the last mood lets go of it.</summary>
public sealed class WGVisorMoodWheel : WGAugmentWheel
{
    private const int IconSize = 24;

    /// <param name="own">What letting go of a mood is called.</param>
    public WGVisorMoodWheel(List<WGVisorMoodPrototype> moods, ProtoId<WGVisorMoodPrototype>? shown, LocId own)
    {
        for (var i = 0; i < moods.Count; i++)
        {
            var mood = moods[i];
            AddOption(i, Loc.GetString(mood.Name ?? string.Empty), shown?.Id == mood.ID, IconOf(mood));
        }

        AddOption(moods.Count, Loc.GetString(own), shown == null, WGFontAwesome.Label("rotate-left", IconSize));
    }

    /// <summary>The icon of a mood on a wheel.</summary>
    public static Label IconOf(WGVisorMoodPrototype mood)
    {
        var icon = WGFontAwesome.Label(mood.Icon, IconSize);
        icon.FontColorOverride = mood.Color ?? Color.White;
        return icon;
    }
}
