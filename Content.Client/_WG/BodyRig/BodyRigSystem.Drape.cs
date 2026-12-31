using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._WG.BodyRig;

// Cloaks that are laid over a body and split at its tail. Each is painted on the body's canvas for the frame and the facing
// it is seen in, as garments with cloth from another side are, and its layer shows that picture where the body is.
public sealed partial class BodyRigSystem
{
    private const string DrapeState = "drape";

    /// <summary>Whether garments hang down the back, by the RSI and state of their art.</summary>
    private readonly Dictionary<(RSI, RSI.StateId), bool> _hanging = new();

    /// <summary>The art of cloaks, by RSI and state; null for one that couldn't be read.</summary>
    private readonly Dictionary<(RSI, RSI.StateId), StateArt?> _cloaks = new();

    /// <summary>Whether what an item is drawn with hangs down the back.</summary>
    private bool Hangs(Item item)
    {
        return item.Layers.Exists(layer =>
        {
            if (layer.Rsi is not { } rsi)
                return false;

            if (!_hanging.TryGetValue((rsi, layer.State), out var hangs))
                _hanging[(rsi, layer.State)] = hangs = Hangs(rsi, layer.State);

            return hangs;
        });
    }

    private bool Hangs(RSI rsi, RSI.StateId state)
    {
        const int size = BodyRigRules.FrameSize;
        if (GetHuman() is not { } human || rsi.Size.X != rsi.Size.Y || rsi.Size.X < size || !rsi.TryGetState(state, out _))
            return false;

        // Larger art has the human in its middle.
        var edge = (rsi.Size.X - size) / 2;
        var shows = new HashSet<Vector2i>(PixelsOf(rsi, state, Robust.Shared.Graphics.RSI.RsiDirection.North));
        return BodyRigDrape.Hangs(human, i => shows.Contains(new Vector2i(i % size + edge, i / size + edge)));
    }

    /// <summary>
    /// Has a layer of a cloak show it laid over the body and split at its tail, if its box says so in the facing and the
    /// frame shown, and has its own art put back if not.
    /// </summary>
    /// <param name="place">Where the cloak goes, its box not solved yet; for one that is shown so, where the picture goes.</param>
    /// <param name="origin">How the layer is drawn without an anchor; the picture isn't.</param>
    private bool ShowDrape(Entity<SpriteComponent?> sprite, Worn worn, string key, int index, Item item, BodyRigCarry carry, ref BodyRigPlace place, ref Rest origin)
    {
        if (sprite.Comp![index] is not SpriteComponent.Layer layer || item.Layers.Find(known => known.Key == key) is not { Rsi: { } rsi } own)
            return false;

        // What is turned goes by its box as other items do, even where its turns make none. So does a cloak of layers of several sizes.
        var turned = BodyRigAnchor.CleanTurn(place.Turn) != 0 || BodyRigAnchor.CleanTurn(carry.Turn) != 0;
        var picture = place.Box is { IsSet: true, Splits: true } && !turned && !place.Hidden && item.Kind == BodyRigItemKind.Cloak
                      && item.Layers.TrueForAll(known => known.Rsi?.Size == rsi.Size && known.Base == Rest.Plain)
            ? DrapeOf(worn, item, own, place, carry)
            : null;
        if (picture == null)
        {
            if (worn.Draped.Remove(key))
                SetArt(sprite, index, layer, rsi, own.State);

            return false;
        }

        worn.Draped.Add(key);
        SetArt(sprite, index, layer, picture, DrapeState);
        var rig = worn.Variant.Rig;
        origin = Rest.Plain;
        place = new BodyRigPlace
        {
            Move = (new System.Numerics.Vector2(rig.Canvas, rig.Canvas) / 2 - BodyRigFit.Middle(rig)).Floored(),
            Order = place.Order,
            Beside = place.Beside,
        };
        return true;
    }

    /// <summary>Gives a layer other art; its animation goes on.</summary>
    private void SetArt(Entity<SpriteComponent?> sprite, int index, SpriteComponent.Layer layer, RSI rsi, RSI.StateId state)
    {
        if (layer.ActualRsi == rsi)
            return;

        var time = layer.AnimationTime;
        _sprite.LayerSetRsi(sprite, index, rsi, state);
        _sprite.LayerSetAnimationTime(sprite, index, time);
    }

    /// <summary>The picture of a layer of a cloak on the body in the frame and the facing shown, made the first time.</summary>
    private RSI? DrapeOf(Worn worn, Item item, ItemLayer own, BodyRigPlace place, BodyRigCarry carry)
    {
        var variant = worn.Variant;
        var posed = worn.Posed is { Maps: not null } frame ? frame : null;
        var by = new Vector2i((int) MathF.Round(carry.Move.X), (int) MathF.Round(carry.Move.Y));
        var side = place.Side(worn.Facing);
        var key = new BodyRigDrapeKey(own.Rsi!, own.State, worn.Facing, side, place.Box, place.Move + by, place.Flip, place.Size);
        return Make((posed?.Cloth ?? variant.Cloth).Drapes, key, MaxCloth, variant, posed, DrapeState, () =>
        {
            if (CloakArt(own) is not { } art)
                return null;

            var size = art.Size.X;
            var solid = new bool[size * size];
            foreach (var layer in item.Layers)
            {
                if (CloakArt(layer) is not { } shown)
                    continue;

                // In any frame: the picture has all of them.
                foreach (var drawn in shown.Of(side))
                {
                    for (var i = 0; i < solid.Length; i++)
                    {
                        solid[i] |= drawn[i * 4 + 3] > BodyRigDrape.Cloth;
                    }
                }
            }

            // In the frame alone: the slit stays at the root of a tail that wags.
            var body = posed == null ? variant.Rig : BodyRigPose.Apply(variant.Rig, posed.Frame);
            var box = place.Box;
            box = box with
            {
                Left = box.Left + place.Move.X + by.X,
                Top = box.Top + place.Move.Y + by.Y,
                RootX = box.HasRoot ? Math.Clamp(box.RootX + by.X, 0, variant.Canvas - 1) : -1,
                RootY = box.HasRoot ? Math.Clamp(box.RootY + by.Y, 0, variant.Canvas - 1) : -1,
            };
            var at = place;
            at.Move += by;
            var laid = BodyRigDrape.Lay(body, variant.Showing, worn.Facing, box, at, solid, size);
            var frames = new List<byte[]>();
            for (var i = 0; i < art.Delays.Length; i++)
            {
                var drawn = art.Of(side)[Math.Min(i, art.Of(side).Length - 1)];
                var sheet = new byte[BodyRigRules.SheetBytes(variant.Canvas)];
                for (var pixel = 0; pixel < laid.Length; pixel++)
                {
                    if (laid[pixel] >= 0)
                        Array.Copy(drawn, laid[pixel] * 4, sheet, BodyRigRules.PixelIndex(variant.Canvas, worn.Facing, pixel % variant.Canvas, pixel / variant.Canvas), 4);
                }

                frames.Add(sheet);
            }

            return new Drawing(DrapeState, frames, art.Delays);
        });
    }

    private StateArt? CloakArt(ItemLayer layer)
    {
        if (layer.Rsi is not { } rsi)
            return null;

        if (_cloaks.TryGetValue((rsi, layer.State), out var known))
            return known;

        StateArt? found = null;
        if (layer.State.Name is { } name && rsi.Size.X == rsi.Size.Y)
            ReadStates(rsi.Path, new[] { name }).TryGetValue(name, out found);

        return _cloaks[(rsi, layer.State)] = found;
    }

}

/// <summary>What a picture of a cloak is made for: a layer of it, the facing, the side of its art, and where it goes.</summary>
public readonly record struct BodyRigDrapeKey(
    RSI Rsi,
    RSI.StateId State,
    int Facing,
    int Side,
    BodyRigBox Box,
    Vector2i Move,
    bool Flip,
    System.Numerics.Vector2 Size);
