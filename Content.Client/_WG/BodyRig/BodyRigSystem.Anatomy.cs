using System.Numerics;
using Content.Client._WG.CustomMarkings;
using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Utility;

namespace Content.Client._WG.BodyRig;

// Anatomy on a custom body. Its art is made for a human's, so it is drawn out on the body's canvas as its anchor has it,
// without what the parts drawn over it hide, once for each frame and step it is seen in. Only those drawn out are kept;
// nothing of it is in the body.
public sealed partial class BodyRigSystem
{
    /// <summary>The most sheets of anatomy kept for a variant, over which all are made again.</summary>
    private const int MaxOrgans = 384;

    private const string OrganState = "organ";

    /// <summary>The shipped art of anatomy, by RSI and state.</summary>
    private readonly Dictionary<ResPath, Dictionary<string, StateArt>> _organArt = new();

    private int _organCount;

    /// <summary>A layer of anatomy on a body: its anchor's slot and the art it shows.</summary>
    /// <param name="Behind">Whether it is art under the body, which no part is drawn over.</param>
    /// <param name="Fronts">Whether it is drawn over clothing where its part is.</param>
    private sealed record Organ(BodyRigAnchorSlot Slot, ResPath Rsi, string State, bool Behind, bool Fronts);

    /// <summary>The copy of a layer of anatomy that shows where the part it is on is drawn over clothing.</summary>
    public static string FrontOf(string key)
    {
        return $"{key}-front";
    }

    /// <summary>
    /// Has a layer show a piece of anatomy on the custom body a humanoid wears from now on, wherever the body has it.
    /// False when it can't be drawn on it.
    /// </summary>
    /// <param name="fronts">Whether it is drawn over clothing where its part is; otherwise it isn't drawn there.</param>
    public bool ShowOrgan(EntityUid uid, string key, BodyRigAnchorSlot slot, ResPath rsi, string state, bool behind, Color color, bool fronts = true)
    {
        if (!_worn.TryGetValue(uid, out var worn)
            || OrganArt(rsi, state) == null
            || !TryComp<SpriteComponent>(uid, out var spriteComp)
            || !_sprite.LayerMapTryGet((uid, spriteComp), key, out var index, false))
        {
            return false;
        }

        var sprite = new Entity<SpriteComponent?>(uid, spriteComp);
        var organ = new Organ(slot, rsi, state, behind, fronts);
        worn.Anatomy[key] = organ;
        _sprite.LayerSetColor(sprite, index, color);

        if (!fronts)
            _sprite.RemoveLayer(sprite, FrontOf(key), false);

        var anchor = AnatomyAnchor(worn.Variant, slot);
        var over = fronts && !behind && anchor.Part >= 0 && Array.IndexOf(worn.Variant.Rig.Parts[anchor.Part].Depth, BodyRigDepth.Front) >= 0;
        if (over && TryGetTop(sprite, FrontKey, out var top))
        {
            if (!_sprite.LayerMapTryGet(sprite, FrontOf(key), out var front, false))
            {
                front = top + 1;
                _sprite.AddBlankLayer((uid, spriteComp), front);
                _sprite.LayerMapSet(sprite, FrontOf(key), front);
            }

            _sprite.LayerSetColor(sprite, front, color);
        }

        ShowAnatomy(sprite, worn, key, organ);
        return true;
    }

    /// <summary>Lets go of a layer given to <see cref="ShowOrgan"/>, for one that shows nothing more.</summary>
    public void DropOrgan(EntityUid uid, string key)
    {
        if (!_worn.TryGetValue(uid, out var worn) || !worn.Anatomy.Remove(key) || !TryComp<SpriteComponent>(uid, out var sprite))
            return;

        _sprite.RemoveLayer((uid, sprite), FrontOf(key), false);
    }

    /// <summary>Keeps showing anatomy on a body that was put on anew, until what shows it has seen to it.</summary>
    private void ReshowAnatomy(Entity<SpriteComponent?> sprite, Worn? old, Worn worn)
    {
        if (old == null)
            return;

        foreach (var (key, organ) in old.Anatomy)
        {
            if (_sprite.LayerMapTryGet(sprite, key, out var index, false) && sprite.Comp![index] is SpriteComponent.Layer { Visible: true } layer)
                ShowOrgan(sprite, key, organ.Slot, organ.Rsi, organ.State, organ.Behind, layer.Color, organ.Fronts);
        }
    }

    /// <summary>Puts a layer of anatomy as the frame and the steps shown have it.</summary>
    private void ShowAnatomy(Entity<SpriteComponent?> sprite, Worn worn, string key, Organ organ)
    {
        var variant = worn.Variant;
        var part = AnatomyAnchor(variant, organ.Slot).Part;
        var looped = part < 0 ? -1 : variant.Baked.Looped.FindIndex(l => l.Parts[part]);
        // A frame that changes the part shows it as it is drawn there.
        var step = looped < 0 || worn.Posed?.Changes[looped] == true ? 0 : worn.Steps[looped];
        ShowOn(key, false);
        ShowOn(FrontOf(key), true);

        void ShowOn(string on, bool front)
        {
            if (!_sprite.LayerMapTryGet(sprite, on, out var index, false)
                || AnatomyArt(variant, organ, front, worn.Posed, looped, step) is not { } art)
            {
                return;
            }

            if (sprite.Comp![index] is SpriteComponent.Layer layer && layer.ActualRsi != art)
            {
                // Another picture starts a layer over, and the art's own animation goes on.
                var time = layer.AnimationTime;
                var runs = layer.State == OrganState;
                _sprite.LayerSetRsi(sprite, index, art, OrganState);
                if (runs)
                    _sprite.LayerSetAnimationTime(sprite, index, time);
            }

            _sprite.LayerSetOffset(sprite, index, BodyOffset(variant.Rig));
            _sprite.LayerSetVisible(sprite, index, true);
        }
    }

    /// <summary>Where a variant's anatomy sits.</summary>
    private static BodyRigAnchor AnatomyAnchor(BodyRigVariant variant, BodyRigAnchorSlot slot)
    {
        if (!variant.Anchors.TryGetValue(slot, out var anchor))
            variant.Anchors[slot] = anchor = BodyRigAnatomy.AnchorOf(variant.Rig, slot);

        return anchor;
    }

    /// <summary>The shipped art of a state, or null when there is none or it isn't for the human frame.</summary>
    private StateArt? OrganArt(ResPath rsi, string state)
    {
        if (!_organArt.TryGetValue(rsi, out var states))
            _organArt[rsi] = states = ReadStates(rsi, null);

        return states.TryGetValue(state, out var art) && art.Size == new Vector2i(BodyRigRules.FrameSize, BodyRigRules.FrameSize) ? art : null;
    }

    /// <summary>Anatomy drawn out for a variant in a frame and a step of the loop its part plays, made the first time it is seen.</summary>
    private RSI? AnatomyArt(BodyRigVariant variant, Organ organ, bool front, BodyRigPosed? posed, int looped, int step)
    {
        var key = new BodyRigOrganKey(organ.Rsi, organ.State, organ.Behind, organ.Slot, front, posed, step);
        if (variant.Organs.TryGetValue(key, out var known))
            return known;

        if (OrganArt(organ.Rsi, organ.State) is not { } art)
            return null;

        if (variant.Organs.Count >= MaxOrgans)
            DropOrgans(variant);

        var frames = DrawOrgan(variant, organ, art, front, posed, step == 0 ? null : variant.Baked.Looped[looped].Frames[step - 1]);
        // Most frames hide something, and all that draw nothing look the same.
        var nothing = frames.TrueForAll(frame => Array.TrueForAll(frame, value => value == 0));
        var blank = new BodyRigOrganKey(ResPath.Empty, "", false, default, false, null, 0);
        if (nothing && variant.Organs.TryGetValue(blank, out var none))
            return variant.Organs[key] = none;

        var name = $"{variant.Name}-organ-{++_organCount}";
        var made = LoadRsi(name, $"Anatomy on custom body {variant.Key}", new Drawing(OrganState, frames, art.Delays).Pack(variant.Canvas));
        if (nothing)
            variant.Organs[blank] = made;

        return variant.Organs[key] = made;
    }

    private void DropOrgans(BodyRigVariant variant)
    {
        foreach (var organ in variant.Organs.Values)
        {
            Forget(organ);
        }

        variant.Organs.Clear();
    }

    /// <summary>A sheet for each frame of the art, as it is on the body's canvas.</summary>
    private static List<byte[]> DrawOrgan(BodyRigVariant variant, Organ organ, StateArt art, bool front, BodyRigPosed? posed, BodyRigFrame? loop)
    {
        var rig = variant.Rig;
        var canvas = variant.Canvas;
        var anchor = AnatomyAnchor(variant, organ.Slot);
        var sheets = new List<byte[]>();
        for (var i = 0; i < art.Delays.Length; i++)
        {
            sheets.Add(new byte[BodyRigRules.SheetBytes(canvas)]);
        }

        var showing = BodyRigRules.Showing(rig, variant.Present);
        if (anchor.Part < 0 || !showing[anchor.Part])
            return sheets;

        var body = rig;
        if (loop != null)
            body = BodyRigPose.Apply(body, loop);

        if (posed != null)
            body = BodyRigPose.Apply(body, posed.Frame);

        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var place = new BodyRigPlace();
            place.Add(anchor, f);
            // In the order of every other item, as the last that shows or hides it decides.
            foreach (var frame in new[] { posed?.Frame, loop })
            {
                if (frame == null)
                    continue;

                place.Add(frame.GetAnchor(organ.Slot), f);
            }

            place.CarryBy(rig, anchor.Slot, BodyRigCarry.Of(rig, new[] { loop, posed?.Frame }, anchor.Part, f));
            if (place.Hidden || !organ.Behind && front != (rig.Parts[anchor.Part].Depth[f] == BodyRigDepth.Front))
                continue;

            var over = organ.Behind ? new List<BodyRigPart>() : DrawnOver(body, showing, anchor, f);
            var view = place.View > 0 ? place.View - 1 : f;
            for (var i = 0; i < sheets.Count; i++)
            {
                DrawFacing(sheets[i], art.Of(view)[i], rig, place, over, f);
            }
        }

        return sheets;
    }

    /// <summary>The parts of a body that are drawn over anatomy in a facing.</summary>
    private static List<BodyRigPart> DrawnOver(BodyRigData body, bool[] showing, BodyRigAnchor anchor, int facing)
    {
        var over = new List<BodyRigPart>();
        if (anchor.Draw == BodyRigDraw.Top)
            return over;

        var reached = false;
        foreach (var part in CustomMarkingSystem.RigOrder(body, facing))
        {
            if (part == anchor.Part)
                reached = true;

            if (reached && showing[part] && (part != anchor.Part || anchor.Draw == BodyRigDraw.Under))
                over.Add(body.Parts[part]);
        }

        return over;
    }

    /// <summary>Draws one facing of a piece of art where its place has it, leaving out what parts drawn over it hide.</summary>
    private static void DrawFacing(byte[] sheet, byte[] art, BodyRigData rig, BodyRigPlace place, List<BodyRigPart> over, int facing)
    {
        const int size = BodyRigRules.FrameSize;
        var middle = new Vector2(size, size) / 2;
        for (var y = 0; y < rig.Canvas; y++)
        {
            for (var x = 0; x < rig.Canvas; x++)
            {
                var there = new Vector2(x + 0.5f - rig.FrameX, y + 0.5f - rig.FrameY) - middle - (Vector2) place.Move;
                var from = (place.Find(there) + middle).Floored();
                if (from.X < 0 || from.Y < 0 || from.X >= size || from.Y >= size)
                    continue;

                var at = (from.Y * size + from.X) * 4;
                if (art[at + 3] == 0 || over.Exists(part => BodyRigRules.Opaque(part, rig.Canvas, facing, x, y)))
                    continue;

                Array.Copy(art, at, sheet, BodyRigRules.PixelIndex(rig.Canvas, facing, x, y), 4);
            }
        }
    }
}

/// <summary>What anatomy drawn out for a body is of.</summary>
public readonly record struct BodyRigOrganKey(
    ResPath Rsi,
    string State,
    bool Behind,
    BodyRigAnchorSlot Slot,
    bool Front,
    BodyRigPosed? Posed,
    int Step);
