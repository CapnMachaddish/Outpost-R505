using Content.Client._WG.BankLedger;
using Content.Shared.Administration;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Administration.UI.PlayerPanel;

// Bank ledger on the Player Panel, for staff with the Admin flag (#1347).
public sealed partial class PlayerPanel
{
    /// <summary>
    /// Adds a Bank ledger button in a row of its own under the panel's buttons. It opens the player's ledger and their
    /// company's full ledger; the server only answers staff with the Admin flag.
    /// </summary>
    private void WGAddBankLedgerButton()
    {
        if (!_adminManager.HasFlag(AdminFlags.Admin) || JobWhitelistsButton.Parent?.Parent is not { } root)
            return;

        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Align = BoxContainer.AlignMode.Center };
        root.AddChild(row);

        var button = new Button
        {
            Text = Loc.GetString("wg-bank-ledger-admin-button"),
            ToolTip = Loc.GetString("wg-bank-ledger-admin-button-tooltip"),
            SetWidth = 136,
            SetHeight = 27,
        };
        button.OnPressed += _ =>
        {
            if (TargetPlayer is { } player)
                IoCManager.Resolve<IEntityManager>().System<WGBankLedgerSystem>().OpenAdmin(player, TargetUsername ?? player.ToString());
        };
        row.AddChild(button);
    }
}
