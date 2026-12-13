using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Graphics.RSI;

namespace Content.Client._WG.BodyRig;

// Garments wrapped around parts that are no limb, such as a barrel. The cloth is taken from a garment's legs, so one
// that has too little there (a coat, a skirt, a vest) ends where the part begins. What such a part shows depends on the
// garment (BodyRigSwatch), so a body's map is made out for each that is worn on it.
public sealed partial class BodyRigSystem
{
    private static readonly int[] Legs = { (int) BodyRigWear.RLeg - 1, (int) BodyRigWear.LLeg - 1 };

    /// <summary>The most garments a body keeps maps for, in each of its frames.</summary>
    private const int MaxCloth = 16;

    private static readonly RsiDirection[] Directions = { RsiDirection.South, RsiDirection.North, RsiDirection.East, RsiDirection.West };

    /// <summary>Whether a worn state covers enough of the legs to wrap around parts, by RSI and state.</summary>
    private readonly Dictionary<(RSI, RSI.StateId), bool> _wrapping = new();

    /// <summary>The cloth of worn states, by RSI and state; null for one without any.</summary>
    private readonly Dictionary<(RSI, RSI.StateId), BodyRigSwatch?> _swatches = new();

    private int _clothCount;

    /// <summary>The map of a refitted layer: its slot, its state, and the worn state whose cloth is wrapped around parts.</summary>
    private sealed record Warp(int Slot, string State, (RSI Rsi, RSI.StateId State)? Cloth);

    /// <summary>The map a worn item is drawn with: whether it wraps is the same for all of its layers.</summary>
    private string MapState(BodyRigVariant variant, int slot, SpriteComponent sprite, IEnumerable<string> layers)
    {
        if (variant.Baked.ShortMaps[slot] == null)
            return BodyRigRules.WarpedSlots[slot];

        foreach (var key in layers)
        {
            if (!key.EndsWith(DisplacementSuffix)
                && _sprite.LayerMapTryGet((sprite.Owner, sprite), key, out var index, false)
                && sprite[index] is SpriteComponent.Layer { ActualRsi: { } rsi } layer
                && CoversLegs(rsi, layer.State))
            {
                return BodyRigRules.WarpedSlots[slot];
            }
        }

        return BodyRigVariant.ShortState(slot);
    }

    /// <summary>What of a layer is wrapped around parts. Nothing of one with no legs, such as a light on a suit.</summary>
    private (RSI, RSI.StateId)? ClothOf(BodyRigVariant variant, int slot, string map, SpriteComponent.Layer layer)
    {
        if (variant.Cloth.Slots[slot] == null
            || map == BodyRigVariant.ShortState(slot)
            || layer.ActualRsi is not { } rsi
            || !CoversLegs(rsi, layer.State))
        {
            return null;
        }

        return (rsi, layer.State);
    }

    /// <summary>Gives a displacement layer the map of the frame its body is in. False when there is no such layer.</summary>
    private bool SetMap(Entity<SpriteComponent?> sprite, Worn worn, string key, Warp warp)
    {
        if (warp.Cloth is { } cloth && ClothMap(worn, warp.Slot, cloth) is { } made)
            return SetArt(sprite, key, made, BodyRigRules.WarpedSlots[warp.Slot]);

        return SetArt(sprite, key, worn.Posed?.Maps ?? worn.Variant.Maps, warp.State);
    }

    /// <summary>The map of a body as a garment goes around it, made the first time it is worn; null if it couldn't be.</summary>
    private RSI? ClothMap(Worn worn, int slot, (RSI Rsi, RSI.StateId State) garment)
    {
        var variant = worn.Variant;
        var posed = worn.Posed is { Maps: not null } frame ? frame : null;
        var cloth = posed?.Cloth ?? variant.Cloth;
        if (cloth.Made.TryGetValue((slot, garment.Rsi, garment.State), out var known))
            return known;

        if (cloth.Slots[slot] is not { } sheets || SwatchOf(garment) is not { } swatch)
            return null;

        if (cloth.Made.Count >= MaxCloth)
        {
            var dropped = cloth.Made.Count * (long) BodyRigRules.SheetBytes(variant.Canvas);
            DropMade(cloth);
            CountCloth(variant, posed, -dropped);
        }

        var state = BodyRigRules.WarpedSlots[slot];
        var name = $"cloth{++_clothCount}";
        var map = BodyRigFabric.Lay(sheets.Map, sheets.Tones, swatch, variant.Canvas);
        _resources.Store(name, variant.Canvas, new List<(string, byte[])> { (state, map) }, false);
        var made = LoadRsi(name, $"The cloth of {garment.State} on custom body {variant.Key}");
        cloth.Made[(slot, garment.Rsi, garment.State)] = made;
        CountCloth(variant, posed, BodyRigRules.SheetBytes(variant.Canvas));
        return made;
    }

    /// <summary>Counts maps towards what the body or its frame takes, unless that was let go of already.</summary>
    private void CountCloth(BodyRigVariant variant, BodyRigPosed? posed, long bytes)
    {
        if (posed != null)
        {
            if (!_baked.Contains(posed))
                return;

            posed.Bytes += bytes;
            _poseBytes += bytes;
        }
        else if (!variant.Evicted)
        {
            variant.Bytes += bytes;
            _variantBytes += bytes;
        }
    }

    private BodyRigSwatch? SwatchOf((RSI Rsi, RSI.StateId State) garment)
    {
        if (_swatches.TryGetValue(garment, out var known))
            return known;

        BodyRigSwatch? swatch = null;
        if (GetHuman() is { } human
            && garment.State.Name is { } name
            && ReadStates(garment.Rsi.Path, new[] { name }).TryGetValue(name, out var art)
            && art.Size == new Vector2i(BodyRigRules.FrameSize, BodyRigRules.FrameSize))
        {
            var facings = new byte[BodyRigRules.Facings][];
            for (var f = 0; f < facings.Length; f++)
            {
                facings[f] = art.Facing(f);
            }

            swatch = BodyRigSwatch.Of(facings, human);
        }

        return _swatches[garment] = swatch;
    }

    /// <summary>Keeps what maps of garments are made from, of the slots that wrap. Returns the size of it.</summary>
    private static long KeepCloth(BodyRigCloth cloth, BodyRigBaked baked)
    {
        var bytes = 0L;
        for (var s = 0; s < cloth.Slots.Length; s++)
        {
            if (baked.Tones[s] is not { } tones)
                continue;

            cloth.Slots[s] = (baked.Maps[s], tones);
            bytes += baked.Maps[s].Length + tones.Length;
        }

        return bytes;
    }

    /// <summary>Lets go of the maps made for garments.</summary>
    private void DropMade(BodyRigCloth cloth)
    {
        foreach (var made in cloth.Made.Values)
        {
            Forget(made);
        }

        cloth.Made.Clear();
    }

    private void DropCloth(BodyRigCloth cloth)
    {
        DropMade(cloth);
        Array.Clear(cloth.Slots);
    }

    private bool CoversLegs(RSI rsi, RSI.StateId state)
    {
        if (_wrapping.TryGetValue((rsi, state), out var known))
            return known;

        return _wrapping[(rsi, state)] = LegCover(rsi, state) >= BodyRigRules.WrapCover;
    }

    /// <summary>The share of a human's legs, as they show from all sides, that a worn state covers.</summary>
    private float LegCover(RSI rsi, RSI.StateId id)
    {
        const int size = BodyRigRules.FrameSize;
        if (GetHuman() is not { } human || rsi.Size != new Vector2i(size, size) || !rsi.TryGetState(id, out var state))
            return 0;

        int covered = 0, total = 0;
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var direction = state.RsiDirections == RsiDirectionType.Dir1 ? RsiDirection.South : Directions[f];
            for (var i = 0; i < size * size; i++)
            {
                if (Array.IndexOf(Legs, human.Shown[f][i]) < 0)
                    continue;

                total++;
                if (_clickMaps.IsOpaque(rsi, id, direction, 0, new Vector2i(i % size, i / size)))
                    covered++;
            }
        }

        return (float) covered / total;
    }
}

/// <summary>What goes around the wrapped parts of a body, in one frame of an animation or as it stands.</summary>
public sealed class BodyRigCloth
{
    /// <summary>For each warped slot that wraps, its map, on which wrapped parts are bare, and the tones of those.</summary>
    public readonly (byte[] Map, byte[] Tones)?[] Slots = new (byte[], byte[])?[BodyRigRules.WarpedSlots.Length];

    /// <summary>The maps made so far, by slot and the worn state they are for; null for one that didn't load.</summary>
    public readonly Dictionary<(int Slot, RSI Rsi, RSI.StateId State), RSI?> Made = new();
}
