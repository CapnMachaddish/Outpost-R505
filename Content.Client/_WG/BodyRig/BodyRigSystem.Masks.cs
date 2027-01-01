using System.Text;
using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._WG.BodyRig;

// Items that go under parts of a body, and the pixels that close a weapon's gaps, which go under the hand around it. An item
// stays on its layer: what is over it is cut out of it by a mask in its own pixels, which a layer beside it hands to its
// shader. A mask is made when it is first needed, and what loops do makes for many: only loops that move something over an
// item count, and only a few are made each time the screen is drawn.
public sealed partial class BodyRigSystem
{
    [Dependency] private IClyde _clyde = default!;

    private const string MaskShader = "WGBodyRigMask";
    private const string UnshadedMaskShader = "WGBodyRigMaskUnshaded";

    /// <summary>The most masks kept for a body, and the most covers they are made from; over them all are made again.</summary>
    private const int MaxMasks = 512;

    private const int MaxCovers = 1024;

    /// <summary>
    /// The most covers and masks that are made for all bodies together each time the screen is drawn. Each takes up to half a
    /// millisecond, and what isn't made yet shows as it did before, or whole.
    /// </summary>
    private int _mostMade = 4;

    /// <summary>How many of them weapons may take now.</summary>
    private int _mostWeapons = 4;

    private int _made;

    /// <summary>What a layer showed when it got its mask; the default for one that has none yet.</summary>
    private readonly record struct Masked(bool Made, int Facing, int Side, bool Flip, bool Draped, RSI? Art, RSI.StateId State);

    /// <summary>How a layer of an item is drawn: where its art goes, how it is without that, and the turned picture it shows instead, if it does.</summary>
    private readonly record struct Drawn(BodyRigPlace Place, Rest Rest, Slant? Slant);

    /// <summary>The bodies that some are still to be made for, the one that waits longest first: those of weapons, which go before all others, and the rest.</summary>
    private readonly List<EntityUid> _unmadeWeapons = new();

    private readonly List<EntityUid> _unmade = new();

    /// <summary>The mask of an item that nothing hides.</summary>
    private Texture? _noMask;

    private Texture NoMask => _noMask ??= Texture.White;

    /// <summary>
    /// Masks that nothing shows any more, by size, to be drawn over. They are never disposed of: what still draws one of those
    /// throws, and sprites are copied where nobody can look.
    /// </summary>
    private readonly Dictionary<Vector2i, Stack<OwnedTexture>> _spareMasks = new();

    /// <summary>Masks that were dropped while something showed them.</summary>
    private readonly HashSet<Texture> _lentMasks = new();

    /// <summary>Whether one more thing may be made for a body now. If not, its turn comes.</summary>
    private static bool MayMake(EntityUid uid, ref int made, int most, List<EntityUid> waiting)
    {
        if (made < most)
        {
            made++;
            return true;
        }

        if (!waiting.Contains(uid))
            waiting.Add(uid);

        return false;
    }

    /// <summary>Makes what bodies wait for, before those that want more get any.</summary>
    private void MakeWaiting()
    {
        _made = 0;
        _madeWounds = 0;
        _madeCuts = 0;
        Serve(_uncut, () => _madeCuts < MaxMadeCuts, ShowCuts);
        // One is kept for bodies that wait for no weapon, or one with several under loops would hold up everybody's hats.
        _mostWeapons = _unmade.Exists(uid => !_unmadeWeapons.Contains(uid)) ? _mostMade - 1 : _mostMade;
        Serve(_unmadeWeapons, () => _made < _mostWeapons, (sprite, worn) => PlaceItems(sprite, worn, true));
        Serve(_unmade, () => _made < _mostMade, (sprite, worn) => PlaceItems(sprite, worn, false));
        _mostWeapons = _mostMade;
        Serve(_unmadeWounds, () => _madeWounds < MaxMadeWounds, ShowWounds);
    }

    /// <summary>Has each body in a line, once at most, show something anew while more may be made.</summary>
    private void Serve(List<EntityUid> waiting, Func<bool> more, Action<Entity<SpriteComponent?>, Worn> show)
    {
        for (var left = waiting.Count; left > 0 && more(); left--)
        {
            var uid = waiting[0];
            waiting.RemoveAt(0);
            if (!_worn.TryGetValue(uid, out var worn) || !TryComp<SpriteComponent>(uid, out var sprite))
                continue;

            // Nobody sees it now. It waits again once it is back.
            if (!IsInSight(uid))
            {
                worn.Waited.Add(waiting);
                continue;
            }

            try
            {
                show((uid, sprite), worn);
            }
            catch (Exception e)
            {
                Fail(worn.Variant.Key, "Showing what it waited for", e);
            }
        }
    }

    /// <summary>Whether a body has an item go over or under a part anywhere, standing or in a frame.</summary>
    private static bool Sorts(BodyRigData rig, BodyRigAnchor anchor, BodyRigItemKind kind)
    {
        static bool Does(BodyRigAnchor? anchor) =>
            anchor != null && Array.Exists(anchor.Orders, order => order is BodyRigOrder.Over or BodyRigOrder.Under);

        return Does(anchor) || rig.Animations.Exists(animation => animation.Frames.Exists(frame => Does(BodyRigSeat.FrameAnchor(frame, anchor, kind))));
    }

    /// <summary>
    /// Readies a layer of an item to be drawn without what parts hide of it, if its anchor or a frame ever has it so. One
    /// that has a shader of its own can't be.
    /// </summary>
    /// <param name="added">Gets the layer that is added, to go when the item does.</param>
    private void AddMask(Entity<SpriteComponent?> sprite, Worn worn, string key, BodyRigAnchor anchor, Item? item, HashSet<string> added)
    {
        worn.Masked.Remove(key);
        var maskKey = $"{key}{DisplacementSuffix}";
        if (item == null
            || !Sorts(worn.Variant.Rig, anchor, item.Kind) && item.Layers.Find(known => known.Key == key)?.Whole == null
            || _sprite.LayerMapTryGet(sprite, maskKey, out _, false)
            || !_sprite.LayerMapTryGet(sprite, key, out var index, false)
            || sprite.Comp![index] is not SpriteComponent.Layer layer)
        {
            return;
        }

        var unshaded = layer.ShaderPrototype == SpriteSystem.UnshadedId;
        if (!unshaded && (layer.ShaderPrototype != null || layer.Shader != null))
            return;

        var mask = _sprite.AddBlankLayer((sprite.Owner, sprite.Comp), index);
        _sprite.LayerMapSet(sprite, maskKey, index);
        _sprite.LayerSetTexture(mask, NoMask);
        mask.CopyToShaderParameters = new SpriteComponent.CopyToShaderParameters(key)
        {
            ParameterTexture = "itemMask",
            ParameterUV = "itemMaskUV",
        };
        sprite.Comp.LayerSetShader(index + 1, unshaded ? UnshadedMaskShader : MaskShader);
        worn.Masked[key] = default;
        added.Add(maskKey);
    }

    /// <summary>
    /// Cuts out of a layer of an item what the parts it goes under hide, or nothing. Until its mask is made it keeps the one
    /// it had, if that was for the same art from the same side. Of another it could hide all, so none of it is cut out then.
    /// </summary>
    private void ShowMask(
        Entity<SpriteComponent?> sprite,
        Worn worn,
        string key,
        SpriteComponent.Layer drawn,
        BodyRigAnchor anchor,
        Item item,
        BodyRigPlace place,
        Drawn how)
    {
        if (!worn.Masked.TryGetValue(key, out var last)
            || !_sprite.LayerMapTryGet(sprite, $"{key}{DisplacementSuffix}", out var index, false)
            || sprite.Comp![index] is not SpriteComponent.Layer mask)
        {
            return;
        }

        var size = drawn.ActualRsi?.Size ?? new Vector2i(BodyRigRules.FrameSize, BodyRigRules.FrameSize);
        // A draped picture lies on the body, so what hides it is the same whichever of them shows.
        var known = item.Layers.Find(layer => layer.Key == key);
        var shown = new Masked(true, worn.Facing, place.Side(worn.Facing), place.Flip, worn.Draped.Contains(key), how.Slant?.Rsi ?? known?.Whole?.Rsi ?? known?.Rsi, known?.State ?? default);
        if (!TryMask(sprite.Owner, worn, key, anchor, item, place, how, size, out var texture))
        {
            // Of a weapon's layers all are cut or none: a new mask of one and an old one of another could hide it together.
            if (item is { IsWeapon: true, Layers.Count: > 1 })
            {
                foreach (var layer in item.Layers)
                {
                    Unmask(sprite, worn, layer.Key);
                }

                return;
            }

            if (last == shown)
                return;
        }

        worn.Masked[key] = shown;
        texture ??= NoMask;
        if (mask.Texture != texture)
            _sprite.LayerSetTexture(mask, texture);
    }

    /// <summary>Has a layer shown whole until its mask is made.</summary>
    private void Unmask(Entity<SpriteComponent?> sprite, Worn worn, string key)
    {
        if (!worn.Masked.ContainsKey(key) || !_sprite.LayerMapTryGet(sprite, $"{key}{DisplacementSuffix}", out var index, false))
            return;

        worn.Masked[key] = default;
        _sprite.LayerSetTexture(sprite, index, NoMask);
    }

    /// <summary>The mask of a layer where its item is now; null when nothing hides any of the item, or too much would. False when its turn is still to come.</summary>
    private bool TryMask(
        EntityUid uid,
        Worn worn,
        string layer,
        BodyRigAnchor anchor,
        Item item,
        BodyRigPlace place,
        Drawn how,
        Vector2i size,
        out Texture? mask)
    {
        mask = null;
        if (place.Hidden)
            return true;

        // An item that can be a weapon needs its own pixels counted, and others may share a mask.
        var variant = worn.Variant;
        var side = place.Side(worn.Facing);
        byte[]? cover = null;
        if (place.Order is BodyRigOrder.Over or BodyRigOrder.Under && !TryCover(uid, worn, place.Order, place.Beside, item.IsWeapon, out cover))
            return false;

        if (cover != null && !BodyRigFit.MayGoUnder(variant.Rig, anchor.Slot, cover, place, ArtOf(item, side)))
            cover = null;

        // What closed its gaps goes under the hand that holds it.
        var added = (how.Slant?.Added ?? item.Layers.Find(known => known.Key == layer)?.Whole?.Added)?[side];
        byte[]? holders = null;
        if (added != null && !TryCover(uid, worn, BodyRigOrder.None, -1, item.IsWeapon, out holders))
            return false;

        if (cover == null && holders == null)
            return true;

        // Its pixels are those of what the layer shows.
        (place, var rest, _) = how;
        var key = new BodyRigMaskKey(cover, holders, added, place.Move, BodyRigAnchor.CleanTurn(place.Turn), place.Flip, place.Size, rest.Offset, rest.Scale, rest.Rotation, size);
        if (variant.Masks.TryGetValue(key, out var known))
        {
            mask = known;
            return true;
        }

        if (!MayMake(uid, ref _made, item.IsWeapon ? _mostWeapons : _mostMade, item.IsWeapon ? _unmadeWeapons : _unmade))
            return false;

        if (variant.Masks.Count >= MaxMasks)
            DropMasks(variant);

        using var image = new Image<Rgba32>(size.X, size.Y);
        for (var y = 0; y < size.Y; y++)
        {
            for (var x = 0; x < size.X; x++)
            {
                var point = FromLayer(new Vector2i(x, y), size, rest);
                var hidden = cover != null ? BodyRigFit.CoverAt(variant.Rig, cover, place, point) : (byte) 0;
                if (holders != null && added![y * size.X + x])
                    hidden = Math.Max(hidden, BodyRigFit.CoverAt(variant.Rig, holders, place, point));

                image[x, y] = new Rgba32(byte.MaxValue, byte.MaxValue, byte.MaxValue, (byte) (byte.MaxValue - hidden));
            }
        }

        mask = variant.Masks[key] = Upload(image);
        return true;
    }

    /// <summary>
    /// How much the parts over an item hide in the facing, the frame and the steps shown, or for no order where the parts are
    /// that hold things. False when its turn is still to come.
    /// </summary>
    private bool TryCover(EntityUid uid, Worn worn, BodyRigOrder order, int beside, bool weapon, out byte[]? cover)
    {
        var variant = worn.Variant;
        var key = (worn.Facing, order, beside, worn.Posed, StepsOver(worn, order, beside));
        if (variant.Covers.TryGetValue(key, out cover))
            return true;

        if (!MayMake(uid, ref _made, weapon ? _mostWeapons : _mostMade, weapon ? _unmadeWeapons : _unmade))
            return false;

        var (frame, moves, loops) = (worn.Posed?.Frame, worn.Posed?.Moves, LoopsOf(worn));
        cover = order == BodyRigOrder.None
            ? BodyRigFit.Holders(variant.Rig, variant.Showing, worn.Facing, frame, moves, loops)
            : BodyRigFit.Cover(variant.Rig, variant.Showing, worn.Facing, order, beside, frame, moves, loops);
        if (cover != null)
            cover = Alike(variant, cover);

        variant.Covers[key] = cover;
        return true;
    }

    /// <summary>A cover, as the one like it if there is one: masks are shared by those.</summary>
    private byte[] Alike(BodyRigVariant variant, byte[] cover)
    {
        if (variant.Covers.Count >= MaxCovers)
        {
            variant.Covers.Clear();
            variant.Shapes.Clear();
            DropMasks(variant);
        }

        var hash = 0;
        for (var i = 0; i < cover.Length; i++)
        {
            if (cover[i] != 0)
                hash = HashCode.Combine(hash, i, cover[i]);
        }

        if (!variant.Shapes.TryGetValue(hash, out var alike))
            variant.Shapes[hash] = alike = new List<byte[]>();

        if (alike.Find(known => known.AsSpan().SequenceEqual(cover)) is { } same)
            return same;

        alike.Add(cover);
        return cover;
    }

    /// <summary>The steps of those loops that have a part over an item with such an order, as one.</summary>
    private static string StepsOver(Worn worn, BodyRigOrder order, int beside)
    {
        var variant = worn.Variant;
        if (variant.Baked.Looped.Count == 0)
            return "";

        if (!variant.LoopsOver.TryGetValue((worn.Facing, order, beside), out var over))
        {
            var parts = order == BodyRigOrder.None
                ? BodyRigFit.FromHolders(variant.Rig, variant.Showing, worn.Facing)
                : BodyRigFit.OverItem(variant.Rig, variant.Showing, worn.Facing, order, beside) ?? new List<int>();
            over = new List<int>();
            for (var i = 0; i < variant.Baked.Looped.Count; i++)
            {
                if (parts.Exists(part => variant.Baked.Looped[i].Parts[part]))
                    over.Add(i);
            }

            variant.LoopsOver[(worn.Facing, order, beside)] = over;
        }

        var steps = new StringBuilder();
        foreach (var loop in over)
        {
            steps.Append(worn.Steps[loop]).Append('.');
        }

        return steps.ToString();
    }

    /// <summary>The frames of the loops that show one, and how far they move each part.</summary>
    private static List<(BodyRigFrame, Vector2i[][])> LoopsOf(Worn worn)
    {
        var loops = new List<(BodyRigFrame, Vector2i[][])>();
        var looped = worn.Variant.Baked.Looped;
        for (var i = 0; i < looped.Count; i++)
        {
            if (worn.Steps[i] > 0)
                loops.Add((looped[i].Frames[worn.Steps[i] - 1], looped[i].Moves[worn.Steps[i] - 1]));
        }

        return loops;
    }

    /// <summary>A mask as a texture, over one that nothing shows any more if there is one of its size.</summary>
    private OwnedTexture Upload(Image<Rgba32> image)
    {
        if (!_spareMasks.TryGetValue(new Vector2i(image.Width, image.Height), out var spare) || !spare.TryPop(out var old))
            return _clyde.LoadTextureFromImage(image, "wg-body-rig-mask");

        old.SetSubImage(Vector2i.Zero, image);
        return old;
    }

    /// <summary>Lets go of a body's masks. Those that no sprite shows are drawn over by others from then on.</summary>
    private void DropMasks(BodyRigVariant variant)
    {
        _lentMasks.UnionWith(variant.Masks.Values);
        variant.Masks.Clear();
        if (_lentMasks.Count == 0)
            return;

        // Those of copies of a wearer too.
        var shown = new HashSet<Texture>();
        var query = AllEntityQuery<SpriteComponent>();
        while (query.MoveNext(out _, out var sprite))
        {
            foreach (var each in sprite.AllLayers)
            {
                if (each is SpriteComponent.Layer { Texture: { } texture } && _lentMasks.Contains(texture))
                    shown.Add(texture);
            }
        }

        foreach (var texture in _lentMasks)
        {
            if (shown.Contains(texture) || texture is not OwnedTexture mask)
                continue;

            if (!_spareMasks.TryGetValue(mask.Size, out var spare))
                _spareMasks[mask.Size] = spare = new Stack<OwnedTexture>();

            if (spare.Count < MaxMasks)
                spare.Push(mask);
        }

        _lentMasks.IntersectWith(shown);
    }
}

/// <summary>What a mask is made for: where the parts over an item are, and where and how one of its layers lies there.</summary>
public readonly record struct BodyRigMaskKey(
    byte[]? Cover,
    byte[]? Holders,
    bool[]? Added,
    Vector2i Move,
    int Turn,
    bool Flip,
    System.Numerics.Vector2 Scale,
    System.Numerics.Vector2 LayerOffset,
    System.Numerics.Vector2 LayerScale,
    Angle LayerRotation,
    Vector2i Size);
