using System.Numerics;
using Content.Client._WG.CustomMarkings.UI;
using Content.Shared._WG.RaceProtogen.Visor;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.RaceProtogen.UI;

/// <summary>The visor editor beside the character studio, showing the visor on the body that is open there.</summary>
public sealed class WGVisorWindow : CustomMarkingWindow
{
    public readonly WGVisorEditor Editor;

    public WGVisorWindow(WGProtogenVisorComponent visor)
    {
        Title = Loc.GetString("wg-visor-window", WGVisorHeads.Name(visor.Kind));
        MinSize = new Vector2(560, 420);
        SetSize = new Vector2(640, 640);
        Editor = new WGVisorEditor(visor) { Margin = new Thickness(6) };
        Contents.AddChild(Editor);
    }
}
