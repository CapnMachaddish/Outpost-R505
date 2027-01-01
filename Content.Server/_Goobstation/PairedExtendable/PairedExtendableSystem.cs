// SPDX-FileCopyrightText: 2025 GoobBot <uristmchands@proton.me>
// SPDX-FileCopyrightText: 2025 gluesniffler <159397573+gluesniffler@users.noreply.github.com>
// SPDX-FileCopyrightText: 2025 pheenty <fedorlukin2006@gmail.com>
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server._WG.BodyRig; // WOLFGATE(Augments)
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Popups;

namespace Content.Server._Goobstation.PairedExtendable;

public sealed class PairedExtendableSystem : EntitySystem
{
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private BodyRigSystem _bodyRig = default!; // WOLFGATE(Augments)

    /// <summary>
    /// Tries to extend or retract an extendable out from the user.
    /// </summary>
    /// <param name="currentExtendable">Current extendable, if any</param>
    /// <param name="newExtendable">New extendable uid</param>
    /// <returns>false if there were to hands, they were busy etc., so an action that triggered this shouldn't be handled</returns>
    // WOLFGATE(Augments): adds the part the extendable comes out of
    public bool ToggleExtendable (EntityUid user, string protoId, HandLocation side, out EntityUid? newExtendable, EntityUid? currentExtendable = null, bool makeUnremovable = true, EntityUid? part = null)
    {
        newExtendable = null;
        var hand = _hands.EnumerateHands(user).FirstOrDefault(hand => hand.Location == side);
        // WOLFGATE(Augments) START: a custom body's limb uses its own hand
        if (part is { } limb && _bodyRig.IsFitted(user))
        {
            var name = _bodyRig.HandOf(user, limb);
            hand = _hands.EnumerateHands(user).FirstOrDefault(own => own.Name == name);
            if (hand == null)
                _popup.PopupEntity(Loc.GetString("wg-augment-no-hand"), user, user);
        }
        // WOLFGATE END

        if (hand == null)
            return false;

        if (hand.HeldEntity is { } activeItem
            && activeItem == currentExtendable)
        {
            Del(activeItem);
            return true;
        }

        // WOLFGATE(Augments) START: a busy hand is refused before the spawn, as a lit lighter heats the tile on spawning
        if (hand.HeldEntity != null)
        {
            _popup.PopupEntity(Loc.GetString("paired-extendable-hand-busy"), user, user);
            return false;
        }
        // WOLFGATE END

        newExtendable = Spawn(protoId, Transform(user).Coordinates);
        if (!_hands.TryPickup(user, newExtendable.Value, hand.Name))
        {
            Del(newExtendable);
            newExtendable = null;
            _popup.PopupEntity(Loc.GetString("paired-extendable-hand-busy"), user, user);
            return false;
        }

        if (makeUnremovable)
            EnsureComp<UnremoveableComponent>(newExtendable.Value);

        return true;
    }
}
