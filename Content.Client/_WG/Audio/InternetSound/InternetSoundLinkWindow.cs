using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._WG.Audio.InternetSound;

/// <summary>Shows where a song's link goes and opens it in the browser only when the player says so (#396).</summary>
public sealed class InternetSoundLinkWindow : DefaultWindow
{
    public InternetSoundLinkWindow(string title, string url)
    {
        Title = Loc.GetString("wg-internet-sound-link-title");
        var host = InternetSoundLinkSystem.HttpsHost(url) ?? url;

        var column = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 8 };
        column.AddChild(new Label { Text = title, ClipText = true });
        column.AddChild(new Label { Text = Loc.GetString("wg-internet-sound-link-confirm", ("host", host)) });
        column.AddChild(new Label { Text = url, ClipText = true, FontColorOverride = Color.Gray });

        var buttons = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        var open = new Button { Text = Loc.GetString("wg-internet-sound-link-open"), HorizontalExpand = true };
        open.OnPressed += _ =>
        {
            IoCManager.Resolve<IUriOpener>().OpenUri(url);
            Close();
        };
        var cancel = new Button { Text = Loc.GetString("wg-internet-sound-link-cancel"), HorizontalExpand = true };
        cancel.OnPressed += _ => Close();
        buttons.AddChild(open);
        buttons.AddChild(cancel);
        column.AddChild(buttons);

        Contents.AddChild(column);
        MinSize = new System.Numerics.Vector2(360, 140);
    }
}
