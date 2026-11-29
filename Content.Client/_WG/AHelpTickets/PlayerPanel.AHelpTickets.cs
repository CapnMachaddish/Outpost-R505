using Content.Client._WG.AHelpTickets;
using Content.Client.UserInterface.Controls;
using Content.Shared.Administration;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Administration.UI.PlayerPanel;

// Provide loadout and Provide ID/PDA on the Player Panel, as the ticket panel offers them.
public sealed partial class PlayerPanel
{
    /// <summary>
    /// Adds Provide loadout and Provide ID/PDA in a row of their own under the panel's buttons, for staff with the Admin
    /// flag who also answer ahelps: the server only takes either from staff who may answer the player's ahelp.
    /// </summary>
    private void WGAddLoadoutButton()
    {
        if (!_adminManager.HasFlag(AdminFlags.Admin) || !_adminManager.HasFlag(AdminFlags.Adminhelp)
            || JobWhitelistsButton.Parent?.Parent is not { } root)
            return;

        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Align = BoxContainer.AlignMode.Center };
        root.AddChild(row);

        var button = new Button
        {
            Text = Loc.GetString("wg-ahelp-action-loadout"),
            ToolTip = Loc.GetString("wg-ahelp-action-loadout-tooltip"),
            SetWidth = 136,
            SetHeight = 27,
        };
        button.OnPressed += _ =>
        {
            if (TargetPlayer is { } player)
                WGLoadoutGrantWindow.Open(IoCManager.Resolve<IEntityManager>(), player, TargetUsername ?? player.ToString());
        };
        row.AddChild(button);

        var id = new ConfirmButton
        {
            Text = Loc.GetString("wg-ahelp-action-id"),
            ToolTip = Loc.GetString("wg-ahelp-action-id-tooltip"),
            SetWidth = 136,
            SetHeight = 27,
        };
        id.OnPressed += _ =>
        {
            if (TargetPlayer is { } player)
                IoCManager.Resolve<IEntityManager>().System<AHelpTicketClientSystem>().ProvideId(player);
        };
        row.AddChild(id);
    }
}
