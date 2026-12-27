using System.Linq;
using Content.Shared._NF.Interaction.Components;
using Content.Shared._NF.Silicons.Borgs;
using Content.Shared.Hands.Components;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Containers;

namespace Content.Shared._NF.Interaction.Systems;

public sealed partial class HandPlaceholderSystem
{
    [Dependency] private SharedPopupSystem _wgPopup = default!;

    /// <summary>Makes a gripper hand that starts empty: its placeholder is stowed where the hand's item would be.</summary>
    /// <param name="home">Where the placeholder goes while the hand holds something.</param>
    public void WgSpawnEmpty(BaseContainer home, BaseContainer items, DroppableBorgItem hand)
    {
        var placeholder = Spawn(Placeholder);
        var comp = Comp<HandPlaceholderComponent>(placeholder);
        comp.Prototype = hand.Id;
        comp.Whitelist = hand.Whitelist;
        comp.Source = home.Owner;
        comp.ContainerId = home.ID;
        Dirty(placeholder, comp);

        _metadata.SetEntityName(placeholder, hand.WgLabel is { } label ? Loc.GetString(label) : _proto.Index(hand.Id).Name);
        _container.Insert(placeholder, items, force: true);
    }

    /// <summary>
    /// Puts an item into an empty gripper hand that takes it: the named hand if it does, then the active one, then any other.
    /// </summary>
    public bool WgTryPickup(EntityUid user, EntityUid item, string? preferred = null)
    {
        if (!TryComp<HandsComponent>(user, out var hands))
            return false;

        var ordered = _hands.EnumerateHands(user, hands).OrderByDescending(hand => hand.Name == preferred).ToArray();
        foreach (var hand in ordered)
        {
            if (!TryComp<HandPlaceholderComponent>(hand.HeldEntity, out var placeholder))
                continue;

            TryToPickUpTarget((hand.HeldEntity.Value, placeholder), item, user);
            if (_hands.IsHolding(user, item, out _, hands))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Takes the item a cyborg swaps out of a slot. It has no bare hand to pick it up with, and left in the slot it kept
    /// the new one out. It goes in a gripper hand that takes it, or beside the cyborg.
    /// </summary>
    public void WgTakeSwapped(EntityUid user, EntityUid item)
    {
        if (!HasComp<BorgChassisComponent>(user) || WgTryPickup(user, item))
            return;

        if (_container.TryRemoveFromContainer(item))
            _transform.DropNextTo(item, user);
    }

    /// <summary>
    /// Takes an item a cyborg clicks in an open storage into any empty gripper hand that takes it, also while the hand in
    /// use holds that storage. False if the hand in use holds something else, which is then used on the item.
    /// </summary>
    public bool WgTakeStored(EntityUid user, EntityUid storage, EntityUid item, out bool taken)
    {
        taken = false;
        if (!HasComp<BorgChassisComponent>(user) || _hands.GetActiveItem(user) is not { } held
            || held != storage && !HasComp<HandPlaceholderComponent>(held))
            return false;

        taken = WgTryPickup(user, item);
        if (!taken)
            _wgPopup.PopupClient(Loc.GetString("wg-borg-no-hand-takes", ("item", item)), user, user);

        return true;
    }
}
