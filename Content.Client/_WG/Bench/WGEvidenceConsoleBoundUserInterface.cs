using Content.Client._NF.Contraband.UI;
using Content.Shared._NF.Contraband.BUI;
using Content.Shared._NF.Contraband.Events;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;

namespace Content.Client._WG.Bench;

/// <summary>Shows the court's evidence console in the contraband exchange's window.</summary>
[UsedImplicitly]
public sealed class WGEvidenceConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    /// <summary>Before each of the window's string ids.</summary>
    private const string Prefix = "wg-evidence-";

    private ContrabandPalletMenu? _menu;

    protected override void Open()
    {
        base.Open();
        _menu = new ContrabandPalletMenu(Prefix);
        _menu.AppraiseRequested += () => SendMessage(new ContrabandPalletAppraiseMessage());
        _menu.SellRequested += () => SendMessage(new ContrabandPalletSellMessage());
        _menu.OnClose += Close;
        _menu.Disclaimer.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("wg-evidence-contraband-pallet-disclaimer")));
        _menu.OpenCentered();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not ContrabandPalletConsoleInterfaceState evidence)
            return;

        _menu?.SetEnabled(evidence.Enabled);
        _menu?.SetAppraisal(evidence.Appraisal);
        _menu?.SetCount(evidence.Count);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _menu?.Close();
    }
}
