using System.Numerics;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._WG.GameHub;

/// <summary>The Gamehub's list of games in a window of its own, for players without a PDA.</summary>
public sealed class WGGameHubWindow : DefaultWindow
{
    public WGGameHubWindow()
    {
        Title = Loc.GetString("wg-gamehub-program-name");
        SetSize = new Vector2(460, 460);
        MinSize = new Vector2(320, 240);
        Contents.AddChild(new ScrollContainer { HScrollEnabled = false, Children = { new WGGameHubFragment(null) } });
    }
}
