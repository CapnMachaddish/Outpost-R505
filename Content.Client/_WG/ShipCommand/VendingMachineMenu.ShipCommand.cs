using Content.Shared._WG.ShipCommand;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client.VendingMachines.UI;

public sealed partial class VendingMachineMenu
{
    /// <summary>What the viewer pays here where it differs from the list, and why; null until the server answers.</summary>
    public WGVendorTermsMessage? WgTerms;

    private RichTextLabel? _wgNotice;

    /// <summary>The viewer's own price for an item, or the listed one.</summary>
    private int WgCustomerPrice(string id, int cost)
    {
        return WgTerms != null && WgTerms.Prices.TryGetValue(id, out var price) ? price : cost;
    }

    /// <summary>A line under the balance saying why the viewer's prices differ, or that the machine won't serve them.</summary>
    private void WgShowTerms()
    {
        if (WgTerms?.Notice is not { } notice)
        {
            if (_wgNotice != null)
                _wgNotice.Visible = false;
            return;
        }

        if (_wgNotice == null)
        {
            _wgNotice = new RichTextLabel { Margin = new Thickness(8, 4, 8, 0), HorizontalExpand = true };
            MainContainer.AddChild(_wgNotice);
            _wgNotice.SetPositionInParent(1);
        }

        _wgNotice.SetMessage(FormattedMessage.FromUnformatted(notice), Color.FromHex("#e8b04a"));
        _wgNotice.Visible = true;
    }
}
