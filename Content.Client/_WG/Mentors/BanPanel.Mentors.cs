using System.Linq;
using Content.Shared._WG.Mentors;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Administration.UI.BanPanel;

public sealed partial class BanPanel
{
    /// <summary>
    /// The Mentor group on the Roles tab: a mentor ban and a Mentor Help mute. Each box keeps its role string as its
    /// text, which the panel sends; what shows is a name in words and a tooltip saying what the ban does.
    /// </summary>
    private void WGAddMentorRoles()
    {
        CreateRoleGroup(Loc.GetString("wg-mentor-ban-panel-group"), MentorBans.Roles, Color.Gold);

        foreach (var box in _roleCheckboxes.Where(b => MentorBans.IsRole(b.Text ?? "")))
        {
            var help = box.Text == MentorBans.HelpRole;
            box.ToolTip = Loc.GetString(help ? "wg-mentor-ban-panel-help-tooltip" : "wg-mentor-ban-panel-mentor-tooltip");
            box.Label.Visible = false;
            box.Label.Parent?.AddChild(new Label
            {
                Text = Loc.GetString(help ? "wg-mentor-ban-panel-help" : "wg-mentor-ban-panel-mentor"),
            });
        }
    }
}
