using System.Numerics;
using Content.Client.Stylesheets;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._WG.FactionLock;

/// <summary>Warns that a spawn would lock an unlocked character to a faction, and proceeds only on confirmation.</summary>
public sealed class WGFactionLockWarningWindow : DefaultWindow
{
    /// <param name="character">The selected character's name.</param>
    /// <param name="jobs">Each job that would lock, with its faction's display name.</param>
    /// <param name="proceed">Runs when the player confirms.</param>
    public WGFactionLockWarningWindow(string character, IReadOnlyList<(string Job, string Faction)> jobs, Action proceed)
    {
        Title = Loc.GetString("wg-faction-lock-warning-title");
        MinSize = new Vector2(360, 200);
        SetWidth = 480; // The height follows the wrapped text.

        var body = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 8, Margin = new Thickness(8) };
        Contents.AddChild(body);
        body.AddChild(Text(Loc.GetString("wg-faction-lock-warning-body", ("character", character), ("count", jobs.Count))));
        foreach (var (job, faction) in jobs)
            body.AddChild(Text(Loc.GetString("wg-faction-lock-warning-entry", ("job", job), ("faction", faction))));
        body.AddChild(Text(Loc.GetString("wg-faction-lock-warning-consequence")));

        var buttons = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8, VerticalExpand = true, VerticalAlignment = VAlignment.Bottom };
        var confirm = new Button { Name = "WGFactionLockConfirm", Text = Loc.GetString("wg-faction-lock-warning-confirm"), HorizontalExpand = true };
        confirm.AddStyleClass(StyleBase.ButtonCaution);
        confirm.OnPressed += _ =>
        {
            Close();
            proceed();
        };
        var cancel = new Button { Name = "WGFactionLockCancel", Text = Loc.GetString("wg-faction-lock-warning-cancel"), HorizontalExpand = true };
        cancel.OnPressed += _ => Close();
        buttons.AddChild(confirm);
        buttons.AddChild(cancel);
        body.AddChild(buttons);
    }

    private static RichTextLabel Text(string text)
    {
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(FormattedMessage.FromUnformatted(text));
        return label;
    }
}
