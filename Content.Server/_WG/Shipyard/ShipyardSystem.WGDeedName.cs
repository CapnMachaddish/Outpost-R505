using Content.Server._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared._WG.Shipyard;
using Content.Shared.Access.Components;

namespace Content.Server._NF.Shipyard.Systems;

/// <summary>A ship goes onto an ID under another name only when the buyer was shown whose it is.</summary>
public sealed partial class ShipyardSystem
{
    /// <summary>The name on the ID in the slot, or null for a voucher or a card with no name.</summary>
    private string? WgDeedName(EntityUid? card)
    {
        if (card is not { } uid || HasComp<ShipyardVoucherComponent>(uid) || !TryComp<IdCardComponent>(uid, out var id))
            return null;

        return string.IsNullOrWhiteSpace(id.FullName) ? null : id.FullName;
    }

    /// <summary>True, with a popup, when the deed would go onto another name's ID and the order didn't name it.</summary>
    private bool WgWrongCard(EntityUid console, EntityUid buyer, EntityUid card, ShipyardConsoleComponent component, ShipyardConsolePurchaseMessage args)
    {
        if (WgDeedName(card) is not { } name || WGDeedRecipient.IsBuyer(name, Name(buyer)) || args.WGForName == name)
            return false;

        ConsolePopup(buyer, Loc.GetString("wg-shipyard-wrong-card", ("name", name)));
        PlayDenySound(buyer, console, component);
        return true;
    }
}
