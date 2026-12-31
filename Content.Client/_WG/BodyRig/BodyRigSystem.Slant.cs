using System.Linq;
using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._WG.BodyRig;

// Items turned by half a quarter, as those drawn on a diagonal are to lie level. A picture of one turned as pixels is made when
// it is first needed, for all wearers, and only the quarters left are a turn of its layer.
public sealed partial class BodyRigSystem
{
    private const string SlantState = "slant";

    /// <summary>The turned pictures, by the art they are of; null where there can't be one.</summary>
    private readonly Dictionary<(RSI, RSI.StateId), Slant?> _slants = new();

    /// <summary>A layer's art turned, and which pixels of each facing were added to close its gaps.</summary>
    private sealed record Slant(RSI Rsi, bool[]?[] Added);

    /// <summary>
    /// Has a layer of an item show its art turned already if its place turns it by half a quarter, and its own again if not.
    /// </summary>
    /// <param name="place">Where the item goes; for one that is shown so, where the picture goes.</param>
    /// <param name="origin">How the layer is drawn without an anchor, and the picture likewise.</param>
    private Slant? ShowSlant(Entity<SpriteComponent?> sprite, Worn worn, string key, int index, Item item, ref BodyRigPlace place, ref Rest origin)
    {
        if (worn.Draped.Contains(key))
        {
            worn.Slanted.Remove(key);
            return null;
        }

        if (sprite.Comp![index] is not SpriteComponent.Layer layer || item.Layers.Find(known => known.Key == key) is not { Rsi: { } rsi } own)
            return null;

        var slant = !place.Hidden
                    && BodyRigSlant.Is(BodyRigAnchor.CleanTurn(place.Turn))
                    && place.Size.X == place.Size.Y
                    && origin.Rotation == Angle.Zero
                    && origin.Scale == System.Numerics.Vector2.One
            ? SlantOf(own, rsi)
            : null;
        if (slant == null)
        {
            if (worn.Slanted.Remove(key))
                SetArt(sprite, index, layer, own.Whole?.Rsi ?? rsi, own.Whole != null ? WholeState : own.State);

            return null;
        }

        worn.Slanted.Add(key);
        SetArt(sprite, index, layer, slant.Rsi, SlantState);
        // It is flipped before it is turned.
        place.Turn += place.Flip ? BodyRigSlant.Turn : -BodyRigSlant.Turn;
        origin = origin with { Offset = (-Angle.FromDegrees(BodyRigSlant.Turn)).RotateVec(origin.Offset) };
        return slant;
    }

    private Slant? SlantOf(ItemLayer own, RSI rsi)
    {
        var key = own.Whole is { } whole ? (whole.Rsi, new RSI.StateId(WholeState)) : (rsi, own.State);
        if (_slants.TryGetValue(key, out var known))
            return known;

        Slant? slant = null;
        try
        {
            slant = MakeSlant(own, rsi);
        }
        catch (Exception e)
        {
            // It has nothing to do with who holds it.
            Log.Error($"Turning {own.State} of {rsi.Path} threw: {e}");
        }

        return _slants[key] = slant;
    }

    private Slant? MakeSlant(ItemLayer own, RSI rsi)
    {
        var art = own.Whole?.Art;
        if (art == null && own.State.Name is { } name)
            ReadStates(rsi.Path, new[] { name }).TryGetValue(name, out art);

        if (art == null || art.Size.X != art.Size.Y)
            return null;

        var size = art.Size.X;
        var turned = BodyRigSlant.SizeOf(art.Frames.SelectMany(frames => frames), size);
        var added = new bool[]?[BodyRigRules.Facings];
        var sheets = art.Delays.Select(_ => new byte[BodyRigRules.SheetBytes(turned)]).ToList();
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var closed = own.Whole?.Added[f];
            var drawn = new bool[turned * turned];
            for (var i = 0; i < sheets.Count; i++)
            {
                var frame = art.Of(f)[Math.Min(i, art.Of(f).Length - 1)];
                var map = BodyRigSlant.Map(frame, size, turned);
                var picture = BodyRigSlant.Paint(frame, map);
                for (var y = 0; y < turned; y++)
                {
                    Array.Copy(picture, y * turned * 4, sheets[i], BodyRigRules.PixelIndex(turned, f, 0, y), turned * 4);
                }

                for (var pixel = 0; closed != null && pixel < map.Length; pixel++)
                {
                    if (map[pixel] < 0)
                        continue;

                    added[f] ??= new bool[map.Length];
                    added[f]![pixel] |= closed[map[pixel]];
                    drawn[pixel] |= !closed[map[pixel]];
                }
            }

            // What another frame has itself is never left out.
            for (var pixel = 0; added[f] != null && pixel < drawn.Length; pixel++)
            {
                added[f]![pixel] &= !drawn[pixel];
            }
        }

        var stored = $"slant{++_wholeCount}";
        return LoadRsi(stored, $"{own.State} of {rsi.Path} turned", new Drawing(SlantState, sheets, art.Delays).Pack(turned)) is { } made ? new Slant(made, added) : null;
    }
}
