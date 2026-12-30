using Content.Shared._WG.RoundSetup;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._WG.RoundSetup;

/// <summary>Lists, by name only, the people the crew tracker may point at (#1302).</summary>
public sealed class WGCrewTrackPicker : DefaultWindow
{
    /// <summary>Raised with the picked body, or null to go back to the tracker's default.</summary>
    public event Action<NetEntity?>? OnChosen;

    public WGCrewTrackPicker(List<WGCrewTrackOption> options, bool inCrew)
    {
        Title = Loc.GetString("wg-round-setup-track-title");
        MinSize = new System.Numerics.Vector2(260, 200);

        var list = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
        var reset = new Button { Text = Loc.GetString(inCrew ? "wg-round-setup-track-default" : "wg-round-setup-track-stop") };
        reset.OnPressed += _ => Choose(null);
        list.AddChild(reset);

        if (options.Count == 0)
            list.AddChild(new Label { Text = Loc.GetString("wg-round-setup-track-none") });

        foreach (var option in options)
        {
            var button = new Button { Text = option.Name, ClipText = true };
            button.OnPressed += _ => Choose(option.Body);
            list.AddChild(button);
        }

        var scroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true };
        scroll.AddChild(list);
        Contents.AddChild(scroll);
    }

    private void Choose(NetEntity? body)
    {
        OnChosen?.Invoke(body);
        Close();
    }
}
