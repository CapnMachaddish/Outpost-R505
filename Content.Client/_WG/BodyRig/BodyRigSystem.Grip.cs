using System.Linq;
using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Graphics.RSI;

namespace Content.Client._WG.BodyRig;

// Weapons held on a custom body, whose art has gaps where a human's hands and arms would be: they are shown whole. A picture of
// each with its gaps closed is made when it is first held, for all wearers. Where the body's own paw or hand shows, what was
// added is left out, so that a hand in the right place is still around the handle.
public sealed partial class BodyRigSystem
{
    private const string WholeState = "whole";

    /// <summary>The art of weapons with their gaps closed, by RSI and state; null for those without any.</summary>
    private readonly Dictionary<(RSI, RSI.StateId), Whole?> _whole = new();

    private int _wholeCount;

    /// <summary>A weapon's art with its gaps closed, as shown and as pixels, and which of those in each facing were added.</summary>
    private sealed record Whole(RSI Rsi, bool[]?[] Added, StateArt Art);

    /// <summary>Has a layer of a weapon just drawn show it whole. One that glows or has another shader stays as it is.</summary>
    private void MakeWhole(Entity<SpriteComponent?> sprite, Item item, string key)
    {
        if (!item.IsWeapon
            || item.Layers.Find(known => known.Key == key) is not { Rsi: { } rsi } own
            || !_sprite.LayerMapTryGet(sprite, key, out var index, false)
            || sprite.Comp![index] is not SpriteComponent.Layer { ShaderPrototype: null, Shader: null } layer
            || WholeOf(rsi, own.State) is not { } whole)
        {
            return;
        }

        SetArt(sprite, index, layer, whole.Rsi, WholeState);
        own.Whole = whole;
    }

    /// <summary>What a weapon's art is shown as on a custom body; null for as it is.</summary>
    /// <returns>The state with its sprite, which has its size: a made state's own is that of the blank it came from.</returns>
    public (RSI Rsi, RSI.State State)? WholeOf(RSI rsi, RSI.State state)
    {
        return WholeOf(rsi, state.StateId) is { } made && made.Rsi.TryGetState(WholeState, out var whole) ? (made.Rsi, whole) : null;
    }

    private Whole? WholeOf(RSI rsi, RSI.StateId id)
    {
        if (_whole.TryGetValue((rsi, id), out var known))
            return known;

        Whole? whole = null;
        try
        {
            whole = CloseGaps(rsi, id);
        }
        catch (Exception e)
        {
            // It has nothing to do with whose hands it is in.
            Log.Error($"Closing the gaps of {id} of {rsi.Path} threw: {e}");
        }

        return _whole[(rsi, id)] = whole;
    }

    private Whole? CloseGaps(RSI rsi, RSI.StateId id)
    {
        var size = rsi.Size.X;
        if (GetHuman() is not { } human
            || size != rsi.Size.Y
            || size < BodyRigRules.FrameSize
            || !rsi.TryGetState(id, out var state)
            || state.RsiDirections == RsiDirectionType.Dir1
            || id.Name is not { } name
            || !ReadStates(rsi.Path, new[] { name }).TryGetValue(name, out var art))
        {
            return null;
        }

        // East and west are after south and north.
        const int firstSide = 2;
        var added = new bool[]?[BodyRigRules.Facings];
        var changed = false;
        var sheets = art.Delays.Select(_ => new byte[BodyRigRules.SheetBytes(size)]).ToList();
        var closed = new byte[BodyRigRules.Facings][][];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            closed[f] = new byte[sheets.Count][];
            for (var i = 0; i < sheets.Count; i++)
            {
                var drawn = art.Of(f)[Math.Min(i, art.Of(f).Length - 1)];
                var opposite = f >= firstSide ? art.Of(BodyRigAnchor.OtherSide(f + 1) - 1) : null;
                if (BodyRigGrip.Whole(human, f, drawn, opposite?[Math.Min(i, opposite.Length - 1)], size) is { } whole)
                {
                    drawn = whole.Art;
                    changed = true;
                    added[f] ??= new bool[size * size];
                    for (var pixel = 0; pixel < whole.Added.Length; pixel++)
                    {
                        added[f]![pixel] |= whole.Added[pixel];
                    }
                }

                closed[f][i] = drawn;
                for (var y = 0; y < size; y++)
                {
                    Array.Copy(drawn, y * size * 4, sheets[i], BodyRigRules.PixelIndex(size, f, 0, y), size * 4);
                }
            }

            // What another frame has itself is never left out.
            for (var pixel = 0; added[f] != null && pixel < added[f]!.Length; pixel++)
            {
                added[f]![pixel] &= art.Of(f).All(drawn => drawn[pixel * 4 + 3] == 0);
            }
        }

        if (!changed)
            return null;

        var stored = $"whole{++_wholeCount}";
        return LoadRsi(stored, $"{name} of {rsi.Path} made whole", new Drawing(WholeState, sheets, art.Delays).Pack(size)) is { } made ? new Whole(made, added, new StateArt(rsi.Size, closed, art.Delays)) : null;
    }
}
