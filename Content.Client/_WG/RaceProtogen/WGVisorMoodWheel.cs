using Content.Client._WG.Augments.UI;
using Content.Client._WG.FontAwesome;
using Content.Shared._WG.RaceProtogen.Visor;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.RaceProtogen;

/// <summary>The wheel of moods a visor can hold. The option after the last mood lets go of it.</summary>
public sealed class WGVisorMoodWheel : WGAugmentWheel
{
    private const int IconSize = 24;

    public WGVisorMoodWheel(List<WGVisorMoodPrototype> moods, ProtoId<WGVisorMoodPrototype>? shown)
    {
        for (var i = 0; i < moods.Count; i++)
        {
            var mood = moods[i];
            var icon = WGFontAwesome.Label(mood.Icon, IconSize);
            icon.FontColorOverride = mood.Color ?? Color.White;
            AddOption(i, Loc.GetString(mood.Name ?? string.Empty), shown?.Id == mood.ID, icon);
        }

        AddOption(moods.Count, Loc.GetString("wg-protogen-visor-own"), shown == null, WGFontAwesome.Label("rotate-left", IconSize));
    }
}
