using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;

namespace Content.Client._WG.BodyRig;

// What other systems draw on a humanoid besides its clothing is drawn for the human frame: a tank on a suit, a cannon
// on a shoulder. Each says once how its layer goes on a custom body, and that is seen to whenever one is put on, drawn
// anew or taken off.
public sealed partial class BodyRigSystem
{
    private readonly Dictionary<EntityUid, Dictionary<string, Overlay>> _overlays = new();

    /// <summary>A layer another system draws on a humanoid, and how it goes on a custom body.</summary>
    private sealed class Overlay
    {
        /// <summary>The anchor it is placed by, or null for a layer a custom body doesn't draw.</summary>
        public BodyRigAnchorSlot? Slot;

        /// <summary>The layer it was last seen as, and how that is drawn without a body.</summary>
        public ISpriteLayer? Layer;

        public Rest Base;
    }

    /// <summary>
    /// Has a layer another system draws on a humanoid go with any custom body it wears: at the body's anchor of a slot,
    /// as clothing of that slot is, or not drawn at all with no slot. It is as it was drawn while no body is worn.
    /// Called again whenever the layer is made anew.
    /// </summary>
    public void FollowBody(EntityUid uid, string key, BodyRigAnchorSlot? slot)
    {
        if (!_overlays.TryGetValue(uid, out var overlays))
            _overlays[uid] = overlays = new Dictionary<string, Overlay>();

        if (!overlays.TryGetValue(key, out var overlay))
            overlays[key] = overlay = new Overlay();

        overlay.Slot = slot;
        if (_worn.TryGetValue(uid, out var worn) && TryComp<SpriteComponent>(uid, out var sprite))
            PlaceOverlay((uid, sprite), worn, key, overlay);
    }

    /// <summary>Lets go of a layer given to <see cref="FollowBody"/>, for one that is being taken off.</summary>
    public void Unfollow(EntityUid uid, string key)
    {
        if (_overlays.TryGetValue(uid, out var overlays) && overlays.Remove(key) && overlays.Count == 0)
            _overlays.Remove(uid);

        ReleaseLayer(uid, key);
    }

    private bool IsOverlay(EntityUid uid, string key)
    {
        return _overlays.TryGetValue(uid, out var overlays) && overlays.ContainsKey(key);
    }

    /// <summary>Puts every overlay of a humanoid where the body it now wears has it.</summary>
    private void PlaceOverlays(Entity<SpriteComponent?> sprite, Worn worn)
    {
        if (!_overlays.TryGetValue(sprite.Owner, out var overlays))
            return;

        foreach (var (key, overlay) in overlays)
        {
            PlaceOverlay(sprite, worn, key, overlay);
        }
    }

    private void PlaceOverlay(Entity<SpriteComponent?> sprite, Worn worn, string key, Overlay overlay)
    {
        if (!_sprite.LayerMapTryGet(sprite, key, out var index, false) || sprite.Comp![index] is not SpriteComponent.Layer layer)
            return;

        // A layer made anew under its key is drawn as its owner has it, not where the one before was put.
        if (!ReferenceEquals(overlay.Layer, layer))
        {
            overlay.Layer = layer;
            overlay.Base = Rest.Of(layer);
            worn.Anchored.Remove(key);
            worn.Veiled.Remove(key);
        }

        if (overlay.Slot is not { } slot)
        {
            Veil(worn, key, layer, true);
            return;
        }

        if (BodyRigSeat.AnchorOf(worn.Variant.Rig, slot) is { } anchor)
            PlaceAt(sprite, worn, key, anchor, overlay.Base);

        // One whose anchor is hidden is veiled: its owner's say over whether it shows comes back as the body comes off.
        worn.Hidden.Remove(key);
    }

    /// <summary>Puts every overlay of a humanoid back as its owner drew it, for a body that is coming off.</summary>
    private void RestOverlays(Entity<SpriteComponent?> sprite, Worn worn)
    {
        if (!_overlays.TryGetValue(sprite.Owner, out var overlays))
            return;

        foreach (var (key, overlay) in overlays)
        {
            worn.Anchored.Remove(key);
            worn.Hidden.Remove(key);
            if (!_sprite.LayerMapTryGet(sprite, key, out var index, false)
                || sprite.Comp![index] is not SpriteComponent.Layer layer
                || !ReferenceEquals(overlay.Layer, layer))
            {
                continue;
            }

            Veil(worn, key, layer, false);
            _sprite.LayerSetOffset(sprite, index, overlay.Base.Offset);
            _sprite.LayerSetRotation(sprite, index, overlay.Base.Rotation);
            _sprite.LayerSetScale(sprite, index, overlay.Base.Scale);
        }
    }
}
