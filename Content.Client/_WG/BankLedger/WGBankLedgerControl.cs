using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.PlayerPanel;

namespace Content.Client._WG.BankLedger;

/// <summary>The button on the Player Panel's Record tab that opens the player's bank ledger.</summary>
public sealed partial class WGBankLedgerControl : WGPlayerPanelSectionControl
{
    [Dependency] private IEntityManager _entMan = default!;

    public override string Id => "BankLedger";

    protected override void Build()
    {
        AddChild(Block(Loc.GetString(Info.Name), MakeButton(
            Loc.GetString("wg-bank-ledger-admin-button"),
            null,
            _ => _entMan.System<WGBankLedgerSystem>().OpenAdmin(View.User, View.Username),
            toolTip: Loc.GetString("wg-bank-ledger-admin-button-tooltip"))));
    }

    protected override void Show(WGPlayerPanelData data)
    {
    }
}
