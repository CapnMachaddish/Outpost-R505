using System.Numerics;
using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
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

    /// <summary>The art of garments that are drawn as pictures, by RSI and state; null for one that can't be.</summary>
    private readonly Dictionary<(RSI, RSI.StateId), StateArt?> _garments = new();

    private RSI? _noMaps;

    /// <summary>The map of a refitted layer: its slot, its state, and the worn state whose cloth is wrapped around parts.</summary>
    /// <param name="Garment">What the layer shows, if some part may take its cloth from another side of it.</param>
    /// <param name="Scale">How large the layer is drawn on a human.</param>
    private sealed record Warp(int Slot, string State, (RSI Rsi, RSI.StateId State)? Cloth, (RSI Rsi, RSI.StateId State)? Garment, Vector2 Scale);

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
        if (ShowPicture(sprite, worn, key, warp) is { } shown)
            return shown;

        if (warp.Cloth is { } cloth && ClothMap(worn, warp.Slot, cloth) is { } made)
            return SetArt(sprite, key, made, BodyRigRules.WarpedSlots[warp.Slot]);

        return SetArt(sprite, key, MapOf(worn, warp.Slot, warp.State), warp.State);
    }

    /// <summary>Gives all displacement layers of a body the maps of the frame it is in, and forgets those that are gone.</summary>
    private void ShowMaps(Entity<SpriteComponent?> sprite, Worn worn)
    {
        foreach (var (key, warp) in worn.Warped)
        {
            if (!SetMap(sprite, worn, key, warp))
                worn.Warped.Remove(key);
        }
    }

    /// <summary>
    /// The map of a slot, or of the flames for -1, in the frame a body is in. What is worn where the frame has none yet isn't
    /// seen until it does.
    /// </summary>
    private RSI MapOf(Worn worn, int slot, string state)
    {
        var variant = worn.Variant;
        if (worn.Posed is not { Maps: { } maps } posed)
            return variant.Maps;

        if (maps.TryGetState(state, out _))
            return maps;

        // Garments there are drawn out for the frame. One that can't be is drawn with the map after all.
        if (slot >= 0 && posed.Cloth.Has(slot)
            && Make(posed.Cloth.Made, (slot, variant.Maps, state), MaxCloth, variant, posed, "map",
                () => new Drawing(state, new List<byte[]> { posed.Cloth.MapOf(slot, state == BodyRigVariant.ShortState(slot), variant.Canvas) }, new float[1], false)) is { } made)
        {
            return made;
        }

        return NoMaps() ?? variant.Maps;
    }

    /// <summary>Maps that show nothing of what they are for.</summary>
    private RSI? NoMaps()
    {
        if (_noMaps != null)
            return _noMaps;

        var nothing = new[] { new byte[BodyRigRules.SheetBytes(BodyRigRules.FrameSize)] };
        var states = new List<BodyRigState> { new(BodyRigVariant.FireState, nothing) };
        for (var s = 0; s < BodyRigRules.WarpedSlots.Length; s++)
        {
            states.Add(new BodyRigState(BodyRigRules.WarpedSlots[s], nothing));
            states.Add(new BodyRigState(BodyRigVariant.ShortState(s), nothing));
        }

        return _noMaps = LoadRsi("nothing", "Maps of nothing", new BodyRigArt(BodyRigRules.FrameSize, states, false));
    }

    /// <summary>The worn state of a layer, for a body some part of which takes cloth from another side of garments.</summary>
    private static (RSI, RSI.StateId)? GarmentOf(BodyRigVariant variant, int slot, SpriteComponent.Layer layer)
    {
        return layer.ActualRsi is { } rsi && TakesSides(variant.Rig, slot) ? (rsi, layer.State) : null;
    }

    /// <summary>Whether some part takes cloth from another side of what is worn in a slot, standing or in a frame.</summary>
    private static bool TakesSides(BodyRigData rig, int slot)
    {
        return rig.Parts.Exists(part => part.Cloth.Has(slot) && BodyRigRules.Covers(slot, part.Wears[slot]))
               || rig.Animations.Exists(animation => animation.Frames.Exists(frame =>
                   frame.Parts.Exists(part => part.Cloth?.Has(slot) == true && BodyRigRules.Covers(slot, rig.Parts[part.Part].Wears[slot]))));
    }

    /// <summary>
    /// Has a garment that no map can put on the body as it is shown drawn as a picture of it there, with a map that moves
    /// nothing. Null for one that is drawn with a map; its own art is put back then.
    /// </summary>
    private bool? ShowPicture(Entity<SpriteComponent?> sprite, Worn worn, string key, Warp warp)
    {
        var layerKey = key.EndsWith(DisplacementSuffix) ? key[..^DisplacementSuffix.Length] : key;
        if (warp.Garment is not { } garment || !_sprite.LayerMapTryGet(sprite, layerKey, out var index, false))
            return null;

        if (PictureOf(worn, warp, garment) is not { } picture)
        {
            if (worn.Pictured.Remove(key))
            {
                _sprite.LayerSetRsi(sprite, index, garment.Rsi, garment.State);
                _sprite.LayerSetScale(sprite, index, warp.Scale * worn.Variant.Baked.Scale);
            }

            return null;
        }

        if (sprite.Comp![index] is SpriteComponent.Layer layer && layer.ActualRsi != picture)
        {
            SetArt(sprite, index, layer, picture, BodyRigRules.WarpedSlots[warp.Slot]);
            _sprite.LayerSetScale(sprite, index, warp.Scale);
        }

        worn.Pictured.Add(key);
        return SetArt(sprite, key, PlainMaps(), BodyRigRules.WarpedSlots[warp.Slot]);
    }

    /// <summary>The stored maps that move nothing.</summary>
    private RSI PlainMaps()
    {
        return _resCache.GetResource<RSIResource>(BodyRigResources.PathFor(PlaceholderMaps)).RSI;
    }

    /// <summary>A garment as the body wears it in the frame shown, made the first time; null where a map does.</summary>
    private RSI? PictureOf(Worn worn, Warp warp, (RSI Rsi, RSI.StateId State) garment)
    {
        var variant = worn.Variant;
        var posed = worn.Posed is { Maps: not null } frame ? frame : null;
        var cloth = posed?.Cloth ?? variant.Cloth;
        if (cloth.Sides[warp.Slot] == null)
            return null;

        var isShort = warp.State == BodyRigVariant.ShortState(warp.Slot);
        return Make(cloth.Pictures, (warp.Slot, garment.Rsi, garment.State, isShort), MaxCloth, variant, posed, "picture", () =>
        {
            if (GarmentArt(garment) is not { } art)
                return null;

            return Painted(cloth, warp.Slot, isShort, art, warp.Cloth is { } wrapped ? SwatchOf(wrapped) : null, variant.Canvas);
        });
    }

    /// <summary>A garment drawn out as a body wears it. Changes nothing, so it may run on any thread.</summary>
    /// <param name="swatch">What of it is wrapped around parts, if anything is.</param>
    private static Drawing? Painted(BodyRigCloth cloth, int slot, bool isShort, StateArt art, BodyRigSwatch? swatch, int canvas)
    {
        if (cloth.Sides[slot] is not { } sheets)
            return null;

        var map = isShort ? sheets.ShortMap ?? sheets.Map : sheets.Map;
        if (map != null && swatch != null && cloth.Slots[slot] is { } tones)
            map = BodyRigFabric.Lay(map, tones.Tones, swatch, canvas);

        var frames = new List<byte[]>();
        for (var i = 0; i < art.Delays.Length; i++)
        {
            var at = i;
            frames.Add(BodyRigFabric.Paint(map, sheets.Sides, facing => art.Of(facing)[Math.Min(at, art.Of(facing).Length - 1)], isShort, canvas));
        }

        return new Drawing(BodyRigRules.WarpedSlots[slot], frames, art.Delays);
    }

    private StateArt? GarmentArt((RSI Rsi, RSI.StateId State) garment)
    {
        if (_garments.TryGetValue(garment, out var known))
            return known;

        StateArt? found = null;
        if (garment.State.Name is { } name
            && ReadStates(garment.Rsi.Path, new[] { name }).TryGetValue(name, out var art)
            && art.Size == new Vector2i(BodyRigRules.FrameSize, BodyRigRules.FrameSize))
        {
            found = art;
        }

        return _garments[garment] = found;
    }

    /// <summary>The map of a body as a garment goes around it, made the first time it is worn; null if it couldn't be.</summary>
    private RSI? ClothMap(Worn worn, int slot, (RSI Rsi, RSI.StateId State) garment)
    {
        var variant = worn.Variant;
        var posed = worn.Posed is { Maps: not null } frame ? frame : null;
        var cloth = posed?.Cloth ?? variant.Cloth;
        if (cloth.Slots[slot] is not { } sheets || SwatchOf(garment) is not { } swatch)
            return null;

        return Make(cloth.Made, (slot, garment.Rsi, garment.State), MaxCloth, variant, posed, "cloth", () => Laid(sheets, slot, swatch, variant.Canvas));
    }

    /// <summary>The map of a body as a garment goes around it. Changes nothing, so it may run on any thread.</summary>
    private static Drawing Laid((byte[] Map, byte[] Tones) sheets, int slot, BodyRigSwatch swatch, int canvas)
    {
        return new Drawing(BodyRigRules.WarpedSlots[slot], new List<byte[]> { BodyRigFabric.Lay(sheets.Map, sheets.Tones, swatch, canvas) }, new float[1], false);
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
            // Without anything wrapped, the map says no more than where on its own side the cloth is.
            if (baked.Sides[s] is { } plain && baked.Tones[s] == null)
            {
                BodyRigFabric.Fold(baked.Maps[s], plain, baked.Canvas);
                cloth.Sides[s] = (null, null, plain);
                bytes += plain.Length * 2L;
                continue;
            }

            if (baked.Sides[s] is { } sides)
            {
                cloth.Sides[s] = (baked.Maps[s], baked.ShortMaps[s], sides);
                bytes += baked.Maps[s].Length + (baked.ShortMaps[s]?.Length ?? 0) + sides.Length * 2L;
            }

            if (baked.Tones[s] is not { } tones)
                continue;

            cloth.Slots[s] = (baked.Maps[s], tones);
            bytes += baked.Maps[s].Length + tones.Length;
        }

        return bytes;
    }

    private void DropCloth(BodyRigCloth cloth)
    {
        Drop(cloth.Made);
        Drop(cloth.Pictures);
        Drop(cloth.Drapes);
        Array.Clear(cloth.Slots);
        Array.Clear(cloth.Sides);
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

    /// <summary>
    /// For each warped slot with cloth from another side of garments, its maps, and where on which side that is; no maps where
    /// that says it of all cloth (<see cref="BodyRigFabric.Fold"/>).
    /// </summary>
    public readonly (byte[]? Map, byte[]? ShortMap, ushort[] Sides)?[] Sides = new (byte[]?, byte[]?, ushort[])?[BodyRigRules.WarpedSlots.Length];

    /// <summary>The garments drawn on the body so far, by slot, worn state and whether they are too short to wrap; null for one that couldn't be.</summary>
    public readonly Dictionary<(int Slot, RSI Rsi, RSI.StateId State, bool Short), (RSI? Art, long Bytes)> Pictures = new();

    /// <summary>The cloaks laid over the body so far; null for one that couldn't be.</summary>
    public readonly Dictionary<BodyRigDrapeKey, (RSI? Art, long Bytes)> Drapes = new();

    /// <summary>The maps made so far, by slot and the worn state they are for; null for one that didn't load.</summary>
    public readonly Dictionary<(int Slot, RSI Rsi, RSI.StateId State), (RSI? Art, long Bytes)> Made = new();

    /// <summary>Whether garments in a slot are drawn out here, so that no plain map was loaded for it.</summary>
    public bool Has(int slot)
    {
        return Slots[slot] != null || Sides[slot] != null;
    }

    /// <summary>The plain map of a slot that <see cref="Has"/> garments drawn out.</summary>
    public byte[] MapOf(int slot, bool isShort, int canvas)
    {
        if (Sides[slot] is not { } sheets)
            return Slots[slot]!.Value.Map;

        return (isShort ? sheets.ShortMap ?? sheets.Map : sheets.Map) ?? BodyRigFabric.Unfold(sheets.Sides, canvas);
    }

    /// <summary>Takes over what another has of the slots.</summary>
    public void Add(BodyRigCloth other)
    {
        for (var s = 0; s < Slots.Length; s++)
        {
            Slots[s] ??= other.Slots[s];
            Sides[s] ??= other.Sides[s];
        }
    }
}
