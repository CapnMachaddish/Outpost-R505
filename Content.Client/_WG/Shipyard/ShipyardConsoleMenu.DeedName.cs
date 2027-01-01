using Content.Shared._NF.Shipyard.BUI;
using Content.Shared._WG.Shipyard;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;

namespace Content.Client._NF.Shipyard.UI;

/// <summary>Says whose ID gets the deed when the card in the slot has another name than the buyer's.</summary>
public sealed partial class ShipyardConsoleMenu
{
    /// <summary>The most of a name a Purchase button shows: the whole of it is on the line under the ID button.</summary>
    private const int ButtonNameLength = 16;

    [Dependency] private IEntityManager _wgEntities = default!;
    [Dependency] private IPlayerManager _wgPlayers = default!;

    /// <summary>The name on the ID in the slot, sent with an order so the server knows the buyer was shown it.</summary>
    public string? WgForName { get; private set; }

    /// <summary>The name to warn with, set only when the ship would go onto another name's ID.</summary>
    private string? _wgOtherName;

    private void WgShowDeedName(ShipyardConsoleInterfaceState state)
    {
        WgForName = state.WGTargetIdName;
        var mine = _wgPlayers.LocalEntity is { } local && _wgEntities.TryGetComponent<MetaDataComponent>(local, out var meta)
            ? meta.EntityName
            : null;

        // A card that already holds a ship is in the slot to sell or rename it.
        _wgOtherName = state.ShipDeedTitle == null && WgForName is { } name && !WGDeedRecipient.IsBuyer(name, mine) ? name : null;
        WgDeedFor.Visible = _wgOtherName != null;
        if (_wgOtherName != null)
            WgDeedFor.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("wg-shipyard-deed-goes-to", ("name", _wgOtherName))));
    }

    /// <summary>Makes a Purchase button's second press name who the ship is for, without widening the row past its edge.</summary>
    private void WgNameRecipient(VesselRow row)
    {
        if (_wgOtherName is not { } name)
            return;

        var cut = name.Length > ButtonNameLength;
        row.Purchase.ConfirmationText = Loc.GetString(cut ? "wg-shipyard-confirm-for-cut" : "wg-shipyard-confirm-for",
            ("name", cut ? name[..ButtonNameLength].TrimEnd() : name));

        // The ship's name is what gives way while the button shows the longer label.
        row.VesselName.ClipText = true;
        row.VesselName.HorizontalAlignment = Control.HAlignment.Stretch;
    }
}
