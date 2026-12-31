using System.Linq;
using Content.Client._WG.NeckSuits;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.GearMounts;
using Content.Shared._WG.LimbTargeting;
using Content.Shared.Body.Systems;
using Content.Shared.Clothing;
using Content.Shared.DisplacementMap;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Inventory;
using Content.Shared.Wieldable.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._WG.BodyRig;

// Clothing on a custom body. Jumpsuits, outer clothing, gloves and shoes are refitted with the body's baked maps,
// at twice the size on a 64 canvas so they reach all of it; everything else, and anything not drawn for the 32x32
// frame, is placed at the slot's anchor. Held items sit at their hand's anchor.
public sealed partial class BodyRigSystem
{
    [Dependency] private WGNeckSuitVisualsSystem _neckSuit = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private WGGearMountSystem _mounts = default!;
    [Dependency] private SharedBodySystem _body = default!;

    /// <summary>How many frames a hand's part is looked for after what it holds is drawn.</summary>
    private const int PartWait = 300;

    /// <summary>What ends the key of a clothing layer's displacement map.</summary>
    private const string DisplacementSuffix = "-displacement";

    private void InitializeClothing()
    {
        SubscribeLocalEvent<EquipmentVisualsUpdatedEvent>(OnEquipmentVisuals);
        SubscribeLocalEvent<HeldVisualsUpdatedEvent>(OnHeldVisuals);
    }

    /// <summary>
    /// Whether an item in a slot is refitted to the custom body its wearer has. It is drawn as for a human then, which
    /// is what the body's maps are made for, rather than as for the wearer's species. Eyewear moved by the body's own
    /// anchor is too: the anchor moves it from where a human wears it, and the species' art is moved already.
    /// </summary>
    public bool Refits(EntityUid wearer, EntityUid item, string slot)
    {
        if (!_worn.TryGetValue(wearer, out var worn))
            return false;

        var visualSlot = _neckSuit.GetVisualSlot(item, slot);
        return BodyRigRules.WarpedIndex(visualSlot) >= 0
               || BodyRigRules.AnchorFor(visualSlot) == BodyRigAnchorSlot.Eyes
               && worn.Variant.Rig.GetAnchor(BodyRigAnchorSlot.Eyes) is { IsEmpty: false };
    }

    /// <summary>The displacement map a slot uses on this wearer, given the one it would use otherwise.</summary>
    public DisplacementData? GetDisplacement(EntityUid wearer, EntityUid item, string slot, DisplacementData? current)
    {
        if (!_worn.TryGetValue(wearer, out var worn))
            return current;

        var warped = BodyRigRules.WarpedIndex(_neckSuit.GetVisualSlot(item, slot));
        return warped < 0 ? null : StandInMaps(warped);
    }

    /// <summary>The map a warped slot's layer is added with, until this body's own replaces it.</summary>
    private static DisplacementData StandInMaps(int warped)
    {
        return new DisplacementData
        {
            SizeMaps = new Dictionary<int, PrototypeLayerData>
            {
                [BodyRigRules.FrameSize] = new()
                {
                    RsiPath = BodyRigResources.PathFor(PlaceholderMaps).ToString(),
                    State = BodyRigRules.WarpedSlots[warped],
                },
            },
        };
    }

    private void OnEquipmentVisuals(EquipmentVisualsUpdatedEvent ev)
    {
        if (!_worn.TryGetValue(ev.Equipee, out var worn)
            || !TryComp<SpriteComponent>(ev.Equipee, out var spriteComp)
            || !_inventory.TryGetSlotEntity(ev.Equipee, ev.Slot, out var item))
            return;

        try
        {
            FitWorn(ev, worn, spriteComp, item.Value);
        }
        catch (Exception e)
        {
            Fail(worn.Variant.Key, $"Fitting the {ev.Slot}", e);
        }
    }

    private void FitWorn(EquipmentVisualsUpdatedEvent ev, Worn worn, SpriteComponent spriteComp, EntityUid item)
    {
        var sprite = new Entity<SpriteComponent?>(ev.Equipee, spriteComp);
        var rig = worn.Variant.Rig;
        if (worn.Bookmarks.TryGetValue(ev.Slot, out var part))
        {
            PlaceGear(sprite, worn, part, ev);
            return;
        }

        var visualSlot = _neckSuit.GetVisualSlot(item, ev.Slot);
        var warpedIndex = BodyRigRules.WarpedIndex(visualSlot);
        var warped = warpedIndex >= 0;
        var map = warped ? MapState(worn.Variant, warpedIndex, spriteComp, ev.RevealedLayers) : string.Empty;
        var placed = ItemOf(sprite, item, BodyRigRules.AnchorFor(visualSlot), ev.RevealedLayers);
        var anchor = BodyRigRules.AnchorFor(visualSlot) is { } slotAnchor ? BodyRigSeat.AnchorOf(rig, slotAnchor, kind: placed?.Kind ?? BodyRigItemKind.Any) : null;
        var removed = new List<string>();
        var masks = new HashSet<string>();
        try
        {
            foreach (var key in ev.RevealedLayers)
            {
                var mapKey = $"{key}{DisplacementSuffix}";
                // What another system draws along with the item goes as it says.
                if (key.EndsWith(DisplacementSuffix)
                    || IsOverlay(ev.Equipee, key)
                    || !_sprite.LayerMapTryGet(sprite, key, out var index, false)
                    || spriteComp[index] is not SpriteComponent.Layer layer)
                {
                    continue;
                }

                worn.Anchored.Remove(key);
                worn.Hidden.Remove(key);
                worn.Warped.Remove(mapKey);
                var frameSized = layer.ActualRsi is not { } rsi || rsi.Size.X == BodyRigRules.FrameSize && rsi.Size.Y == BodyRigRules.FrameSize;
                if (warped && frameSized)
                {
                    // Art there is only for the species has no map, and stays as it is.
                    if (!_sprite.LayerMapTryGet(sprite, mapKey, out _, false))
                        continue;

                    worn.Refitted.Add(layer);
                    worn.Pictured.Remove(mapKey);
                    var scale = layer.Scale;
                    _sprite.LayerSetScale(sprite, index, scale * worn.Variant.Baked.Scale);
                    _sprite.LayerSetOffset(sprite, index, layer.Offset + BodyOffset(rig));

                    // The layer was added with the stand-in map; this body's own replaces it.
                    var warp = new Warp(warpedIndex, map, ClothOf(worn.Variant, warpedIndex, map, layer), GarmentOf(worn.Variant, warpedIndex, layer), scale);
                    worn.Warped[mapKey] = warp;
                    SetMap(sprite, worn, mapKey, warp);
                    continue;
                }

                // A map drawn for the 32x32 frame would tear a larger sprite apart.
                if (warped && _sprite.RemoveLayer(sprite, mapKey, false))
                {
                    removed.Add(mapKey);
                    // The map was under the layer, which moved down into its place.
                    if (_sprite.LayerMapTryGet(sprite, key, out index, false))
                        spriteComp.LayerSetShader(index, (ShaderInstance?) null);
                }

                if (anchor == null)
                    continue;

                worn.Viewed.Remove(key);
                worn.Draped.Remove(key);
                worn.Slanted.Remove(key);
                AddMask(sprite, worn, key, anchor, placed, masks);
                Anchor(sprite, worn, key, anchor, placed);
            }
        }
        finally
        {
            // Clothing takes off the layers listed here when the item goes.
            ev.RevealedLayers.ExceptWith(removed);
            ev.RevealedLayers.UnionWith(masks);
        }
    }

    /// <summary>
    /// Gear on a mount is drawn at the depth its part is, which differs by facing while layers can't move: a copy of it
    /// goes at each depth the part is drawn at, and the facing decides which is seen.
    /// </summary>
    private void PlaceGear(Entity<SpriteComponent?> sprite, Worn worn, int part, EquipmentVisualsUpdatedEvent ev)
    {
        var rig = worn.Variant.Rig;
        var anchor = rig.GetAnchor(BodyRigAnchorSlot.Mount, part) ?? new BodyRigAnchor { Slot = BodyRigAnchorSlot.Mount, Part = part };
        foreach (var key in new List<string>(ev.RevealedLayers))
        {
            if (!_sprite.LayerMapTryGet(sprite, key, out var index, false) || sprite.Comp![index] is not SpriteComponent.Layer layer)
                continue;

            worn.Anchored.Remove(key);
            var origin = Rest.Of(layer);
            foreach (var depth in new[] { BodyRigDepth.Behind, BodyRigDepth.Front })
            {
                var beside = depth == BodyRigDepth.Behind ? BehindKey : FrontKey;
                if (Array.IndexOf(rig.Parts[part].Depth, depth) < 0 || layer.ActualRsi is not { } rsi
                    || !TryGetTop(sprite, beside, out var at))
                    continue;

                var copy = $"{key}-{depth}";
                var copyIndex = _sprite.AddRsiLayer(sprite, layer.State, rsi, at + 1);
                _sprite.LayerMapSet(sprite, copy, copyIndex);
                _sprite.LayerSetColor(sprite, copyIndex, layer.Color);
                _sprite.LayerSetScale(sprite, copyIndex, layer.Scale);
                // Clothing takes off the layers listed here when the item goes.
                ev.RevealedLayers.Add(copy);
                worn.Gear[copy] = (part, depth, IsNeverSeen(rig, anchor));
                PlaceAt(sprite, worn, copy, anchor, origin);
            }

            worn.Gear[key] = (part, BodyRigDepth.Body, IsNeverSeen(rig, anchor));
            PlaceAt(sprite, worn, key, anchor, origin);
        }

        ShowGear(sprite, worn);
    }

    private void ShowGear(Entity<SpriteComponent?> sprite, Worn worn)
    {
        foreach (var (key, (part, depth, hidden)) in worn.Gear)
        {
            if (_sprite.LayerMapTryGet(sprite, key, out var index, false))
                _sprite.LayerSetVisible(sprite, index, !hidden && worn.Variant.Rig.Parts[part].Depth[worn.Facing] == depth);
        }
    }

    private void OnHeldVisuals(HeldVisualsUpdatedEvent ev)
    {
        if (!_worn.TryGetValue(ev.User, out var worn) || !TryComp<SpriteComponent>(ev.User, out var spriteComp))
            return;

        try
        {
            FitHeld(ev, worn, spriteComp);
        }
        catch (Exception e)
        {
            Fail(worn.Variant.Key, "Fitting what is held", e);
        }
    }

    private void FitHeld(HeldVisualsUpdatedEvent ev, Worn worn, SpriteComponent spriteComp)
    {
        var sprite = new Entity<SpriteComponent?>(ev.User, spriteComp);
        var hand = _handVisuals.WgHolderOf(ev.User, ev.RevealedLayers);
        var held = ItemOf(sprite, hand?.HeldEntity, BodyRigAnchorSlot.Hand, ev.RevealedLayers);
        var kind = held?.Kind ?? BodyRigItemKind.Any;
        if (hand is { HeldEntity: { } item } && HasComp<WieldableComponent>(item))
            worn.Wielding[hand.Name] = (item, IsWielded(item));
        else if (hand != null)
            worn.Wielding.Remove(hand.Name);

        if (held != null)
        {
            // Before any is placed, as they are placed by what all of them show.
            (held.IsHeld, held.IsLeft) = (true, hand != null ? hand.Location == HandLocation.Left : ev.RevealedLayers.Any(key => key.Contains("left")));
            foreach (var layer in held.Layers)
            {
                MakeWhole(sprite, held, layer.Key);
            }
        }

        var masks = new HashSet<string>();
        try
        {
            foreach (var key in ev.RevealedLayers)
            {
                if (key.EndsWith(DisplacementSuffix))
                    continue;

                var side = hand?.Location switch
                {
                    HandLocation.Left => BodyRigSide.Left,
                    HandLocation.Right => BodyRigSide.Right,
                    HandLocation.Middle => BodyRigSide.Middle,
                    _ => key.Contains("left") ? BodyRigSide.Left
                        : key.Contains("right") ? BodyRigSide.Right
                        : BodyRigSide.Middle,
                };

                // The layer is new, and the item before it may have been drawn elsewhere.
                worn.Anchored.Remove(key);
                worn.Hidden.Remove(key);

                // The hand's own anchor, as another may be on its side; its side's while its part isn't known here.
                if (hand == null || !TryHandAnchor(ev.User, worn.Variant.Rig, hand.Name, kind, out var anchor))
                {
                    anchor = BodyRigSeat.HandAnchor(worn.Variant.Rig, worn.Variant.Showing, side, kind);
                    if (hand != null && worn.Unplaced.Add(hand.Name))
                        worn.UnplacedFrames = PartWait;
                }
                else
                {
                    worn.Unplaced.Remove(hand.Name);
                }

                // A weapon made whole goes by where the body's hands are, wherever it is held.
                if (anchor == null && held?.Layers.Find(known => known.Key == key)?.Whole != null)
                    anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hand };

                if (anchor == null)
                    continue;

                worn.Viewed.Remove(key);
                worn.Draped.Remove(key);
                worn.Slanted.Remove(key);
                AddMask(sprite, worn, key, anchor, held, masks);
                Anchor(sprite, worn, key, anchor, held);
            }
        }
        finally
        {
            ev.RevealedLayers.UnionWith(masks);
        }
    }

    /// <summary>
    /// Draws what is held anew once the part of a hand is known. A body's parts may arrive after what it holds is drawn.
    /// </summary>
    private void PlaceHeld(EntityUid uid, Worn worn)
    {
        if (worn.Unplaced.Count == 0)
            return;

        if (--worn.UnplacedFrames <= 0)
        {
            worn.Unplaced.Clear();
            return;
        }

        foreach (var hand in worn.Unplaced)
        {
            if (!TryHandAnchor(uid, worn.Variant.Rig, hand, BodyRigItemKind.Any, out _))
                continue;

            worn.Unplaced.Clear();
            _handVisuals.WgRefreshHands(uid);
            return;
        }
    }

    /// <summary>The anchor of the part a hand is, if any. False while the part isn't known to be one of the body's.</summary>
    private bool TryHandAnchor(EntityUid uid, BodyRigData rig, string hand, BodyRigItemKind kind, out BodyRigAnchor? anchor)
    {
        anchor = null;
        if (_body.WgPartOf(uid, hand) is not { } limb
            || !TryComp<WGLimbComponent>(limb, out var place)
            || place.Order < 0
            || place.Order >= rig.Parts.Count
            || !BodyRigRules.Can(rig.Parts[place.Order], BodyRigAbility.Holds))
        {
            return false;
        }

        anchor = rig.Parts[place.Order] is { Kind: BodyRigKind.Hand, Side: not BodyRigSide.Middle }
            ? BodyRigSeat.AnchorOf(rig, BodyRigAnchorSlot.Hand, place.Order, kind)
            : rig.AnchorFor(BodyRigAnchorSlot.Hand, place.Order, kind);
        return true;
    }
}
