using System.Numerics;
using System.Text;
using Content.Client._WG.BodyRig;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._WG.CustomMarkings;

// Markings on a custom body. The body's parts own the marking's pixels, in each facing's draw order, so a lost part
// takes the art on it along and the reach limit follows the custom outline. Layers sit around the body's three
// composites by placement, a 64 marking is offset as the composites are, and erase masks don't apply: the player
// edits the part itself.
public sealed partial class CustomMarkingSystem
{
    [Dependency] private BodyRigSystem _bodyRig = default!;

    /// <summary>The custom body a humanoid is drawn with now, or null for its species' own.</summary>
    public BodyRigVariant? RigOf(EntityUid uid)
    {
        return _bodyRig.TryGetWorn(uid, out var variant) ? variant : null;
    }

    /// <summary>
    /// Whether art on a canvas of a size is drawn on a humanoid: 32 always, a larger canvas only on a custom body of
    /// that size.
    /// </summary>
    public bool CanWear(EntityUid uid, int canvas)
    {
        return canvas == CustomMarkingRules.FrameSize || RigOf(uid)?.Canvas == canvas;
    }

    /// <summary>The size of a character's custom body: 32 for a species' own, or one whose data isn't here yet.</summary>
    public int BodyCanvas(HumanoidCharacterProfile? profile)
    {
        return profile?.BodyRig is { } hash && _cfg.GetCVar(BodyRigCVars.Enabled) && _bodyRig.TryGetBody(hash, out var rig)
            ? rig.Canvas
            : CustomMarkingRules.FrameSize;
    }

    /// <summary>
    /// Where the middle of a marking's canvas sits from the entity's position: on a 64 custom body a 64 marking
    /// lies on the body's canvas, offset as its composites are; anything else is centred on the entity.
    /// </summary>
    public Vector2 CanvasOffset(EntityUid uid, int canvas)
    {
        return RigOf(uid) is { } rig && rig.Canvas == canvas ? BodyRigSystem.BodyOffset(rig.Rig) : Vector2.Zero;
    }

    /// <summary>Where on a custom body's canvas a marking's corner is: the human frame's corner for 32 art on a 64 body.</summary>
    private static Vector2i RigCorner(BodyRigVariant rig, int canvas)
    {
        return canvas == rig.Canvas ? Vector2i.Zero : new Vector2i(rig.Rig.FrameX, rig.Rig.FrameY);
    }

    /// <summary>
    /// Where a placement's layer goes on a custom body: under <c>behind</c>, over <c>body</c> and under the
    /// jumpsuit, with the hair, or over <c>front</c>. Null, for the top, when there is nothing over it.
    /// </summary>
    private int? GetRigLayerIndex(Entity<SpriteComponent?> sprite, CustomMarkingPlacement placement)
    {
        switch (placement)
        {
            case CustomMarkingPlacement.Behind:
                return _sprite.LayerMapTryGet(sprite, BodyRigSystem.BehindKey, out var behind, false) ? behind : 0;
            case CustomMarkingPlacement.Hair:
                return GetIndexOverHead(sprite);
            case CustomMarkingPlacement.Front:
                if (!_sprite.LayerMapTryGet(sprite, BodyRigSystem.FrontKey, out var front, false))
                    return null;

                // Under the restraints, as the composite is.
                if (_sprite.LayerMapTryGet(sprite, HumanoidVisualLayers.Handcuffs, out var cuffs, false) && cuffs > front)
                    return cuffs;

                return OverMarkings(sprite, _bodyRig.TryGetTop(sprite, BodyRigSystem.FrontKey, out var top) ? top + 1 : front + 1);
            default:
                if (!_sprite.LayerMapTryGet(sprite, BodyRigSystem.BodyKey, out var body, false))
                    return null;

                // Art on the skin is under the underwear shown on the body.
                if (placement == CustomMarkingPlacement.Skin && _bodyRig.UnderwearIndex(sprite) is { } underwear && underwear > body)
                    return underwear;

                if (_sprite.LayerMapTryGet(sprite, "jumpsuit", out var jumpsuit, false) && jumpsuit > body)
                    return jumpsuit;

                return OverMarkings(sprite, _bodyRig.TryGetTop(sprite, BodyRigSystem.BodyKey, out var over) ? over + 1 : body + 1);
        }
    }

    /// <summary>An index moved past the markings' layers already there, so later markings go over earlier ones.</summary>
    private int OverMarkings(Entity<SpriteComponent?> sprite, int index)
    {
        if (!TryComp<HumanoidAppearanceComponent>(sprite, out var humanoid))
            return index;

        foreach (var key in humanoid.ClientCustomMarkingLayers)
        {
            if (_sprite.LayerMapTryGet(sprite, key, out var layer, false) && layer == index)
                index++;
        }

        return index;
    }

    /// <summary>For all of a marking that lies on no part whose loops move it.</summary>
    private const int WholeBody = -1;

    /// <summary>The key of the layer of a marking's piece on a looping part, from that of the rest of it.</summary>
    public static string OnLoop(string key, int looped)
    {
        return looped == WholeBody ? key : $"{key}-loop-{looped}";
    }

    /// <summary>
    /// What a marking on a body is drawn as: the body's looping parts whose loops move, each with a piece of it, and
    /// the rest. Art at the hair anchor is moved with the hair already.
    /// </summary>
    private static IEnumerable<int> PiecesOf(BodyRigVariant? rig, CustomMarkingPlacement placement, int canvas)
    {
        yield return WholeBody;
        if (rig == null || IsHairAnchored(placement, canvas))
            yield break;

        for (var i = 0; i < rig.Baked.Looped.Count; i++)
        {
            if (rig.Baked.Looped[i].Travels)
                yield return i;
        }
    }

    /// <summary>How deep a placement lies among a custom body's parts: parts at a depth below this draw under the art.</summary>
    private static int RigDepthUnder(CustomMarkingPlacement placement)
    {
        return placement switch
        {
            CustomMarkingPlacement.Behind => (int) BodyRigDepth.Behind,
            CustomMarkingPlacement.Front => (int) BodyRigDepth.Front + 1,
            _ => (int) BodyRigDepth.Front,
        };
    }

    /// <summary>A custom body's parts in one facing, all of them whether shown or lost, lowest drawn first.</summary>
    internal static int[] RigOrder(BodyRigData rig, int facing)
    {
        var order = new int[rig.Parts.Count];
        for (var i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        Array.Sort(order, (a, b) =>
        {
            var pa = rig.Parts[a];
            var pb = rig.Parts[b];
            var depth = pa.Depth[facing].CompareTo(pb.Depth[facing]);
            if (depth != 0)
                return depth;

            var within = pa.Order[facing].CompareTo(pb.Order[facing]);
            return within != 0 ? within : a.CompareTo(b);
        });

        return order;
    }

    /// <summary>A custom body's parts in each facing, as <see cref="RigOrder"/> has them.</summary>
    private static int[][] RigOrders(BodyRigData rig)
    {
        var orders = new int[CustomMarkingRules.Facings][];
        for (var facing = 0; facing < orders.Length; facing++)
        {
            orders[facing] = RigOrder(rig, facing);
        }

        return orders;
    }

    /// <summary>Whether the owner of a pixel, by its number in a facing's draw order, is a leg or a foot.</summary>
    private static bool OnRigLeg(BodyRigData rig, int[][] orders, int facing, byte owner)
    {
        return owner != CustomMarkingSections.None && owner <= rig.Parts.Count
               && rig.Parts[orders[facing][owner - 1]].Kind is BodyRigKind.Leg or BodyRigKind.Foot;
    }

    /// <summary>
    /// The hair and facial hair a custom body shows, at its hair anchor: the only species sprites it keeps that art
    /// can lie on.
    /// </summary>
    private List<Part> FindRigExtras(Entity<SpriteComponent?> sprite)
    {
        var hair = new HashSet<int>();
        GetHairLayers(sprite, hair);
        // Without the reach limit hidden hair is listed too, so art on it goes with it.
        var extras = FindExtras(sprite, new List<Part>(), !BodyReach);
        extras.RemoveAll(extra => !hair.Contains(extra.Index));
        return extras;
    }

    /// <summary>
    /// What owns each pixel of a marking on a custom body, in the form <see cref="CustomMarkingSections"/> builds:
    /// the body's parts, numbered in each facing's draw order, then its hair. Sized by the marking's canvas.
    /// </summary>
    /// <param name="trim">Whether only what lies on the body's parts is in reach, as for underwear.</param>
    /// <param name="body">A name for the body as far as the map goes, for keying what is made from it.</param>
    private byte[] RigSectionsFor(
        BodyRigVariant rig,
        List<Part> extras,
        int canvas,
        CustomMarkingPlacement placement,
        bool trim,
        out string body)
    {
        var data = rig.Rig;
        var under = RigDepthUnder(placement);
        var corner = RigCorner(rig, canvas);
        var hairAnchor = data.GetAnchor(BodyRigAnchorSlot.Hair);
        // 32 art on the hair moves with the hair anchor, so what it lies on is read that far off.
        var anchored = IsHairAnchored(placement, canvas) && hairAnchor != null;

        var key = new StringBuilder("rig:").Append(rig.Key).Append(':').Append(canvas).Append(':').Append(under)
            .Append(anchored ? ":hair" : string.Empty).Append(trim ? ":trim" : string.Empty).Append('#');
        foreach (var extra in extras)
        {
            key.Append(extra.Rsi.Path.ToString()).Append(':').Append(extra.State.Name).Append('|');
        }

        body = key.ToString();
        if (_sections.TryGetValue(body, out var known))
            return known;

        if (_sections.Count >= MaxSections)
            _sections.Clear();

        var orders = RigOrders(data);
        var counts = new int[CustomMarkingRules.Facings];
        for (var facing = 0; facing < orders.Length; facing++)
        {
            foreach (var part in orders[facing])
            {
                if ((int) data.Parts[part].Depth[facing] < under)
                    counts[facing]++;
            }
        }

        var limbs = data.Parts.Count;
        var map = CustomMarkingSections.Build(limbs, facing => counts[facing], extras.Count, Opaque, canvas);
        if (trim)
            CustomMarkingSections.Trim(map, (part, facing, x, y) => part < limbs && Opaque(part, facing, x, y), canvas);

        return _sections[body] = map;

        bool Opaque(int part, int facing, int x, int y)
        {
            var at = anchored ? OnHair(x, y, facing, true) : new Vector2i(x, y);
            var atX = at.X + corner.X;
            var atY = at.Y + corner.Y;
            if (part < limbs)
            {
                return atX >= 0 && atY >= 0 && atX < rig.Canvas && atY < rig.Canvas
                       && BodyRigRules.Opaque(data.Parts[orders[facing][part]], rig.Canvas, facing, atX, atY);
            }

            // Hair is drawn in the human frame, as the hair anchor has it.
            var hair = anchored ? new Vector2i(x, y) : OnHair(atX - data.FrameX, atY - data.FrameY, facing, false);
            return extras[part - limbs].IsOpaque(_clickMap, facing, hair.X, hair.Y);
        }

        // Where the hair anchor takes a pixel of the human frame, or which one it takes there.
        Vector2i OnHair(int x, int y, int facing, bool there)
        {
            if (hairAnchor == null)
                return new Vector2i(x, y);

            var place = new BodyRigPlace();
            place.Add(hairAnchor, facing);
            var middle = new Vector2(BodyRigRules.FrameSize, BodyRigRules.FrameSize) / 2;
            var from = new Vector2(x + 0.5f, y + 0.5f) - middle;
            var to = there
                ? place.Put(from) + (Vector2) place.Move
                : place.Find(from - (Vector2) place.Move);
            return (to + middle).Floored();
        }
    }

    /// <summary>
    /// What to draw for a marking on a custom body: the drawing without what lies on a lost part or, with the reach
    /// limit, off the body. Null for art that can't be read.
    /// </summary>
    /// <param name="piece">The looping part whose piece is drawn, or <see cref="WholeBody"/> for the rest.</param>
    /// <param name="step">The step of that part's loops, which moves the art along with what it lies on.</param>
    /// <param name="posed">The frame the body is in, which does so too.</param>
    /// <param name="facings">The facings drawn, a bit each; the others are left blank.</param>
    /// <param name="share">Which part of the drawing is wanted.</param>
    private Shown? ArtForRig(
        Entity<SpriteComponent?> sprite,
        CustomMarking marking,
        RSI whole,
        BodyRigVariant rig,
        int canvas,
        int piece = WholeBody,
        int step = 0,
        BodyRigPosed? posed = null,
        int facings = CustomMarkingSides.All,
        Share share = Share.All)
    {
        var extras = FindRigExtras(sprite);
        var trim = IsTrimmed(sprite.Owner, marking.Placement);
        var sections = RigSectionsFor(rig, extras, canvas, marking.Placement, trim, out var body);
        var showing = BodyRigRules.Showing(rig.Rig, rig.Present);
        var key = new StringBuilder(marking.Hash).Append('|').Append(body).Append('|');
        foreach (var shows in showing)
        {
            key.Append(shows ? '+' : '-');
        }

        foreach (var extra in extras)
        {
            key.Append(extra.Hidden ? '-' : '+');
        }

        var looped = new List<int>(PiecesOf(rig, marking.Placement, canvas));
        var anchored = IsHairAnchored(marking.Placement, canvas);
        key.Append('|').Append(piece).Append('|').Append(step);
        // The same art is drawn another way there, even on a body without a hair anchor, whose map is the same.
        if (anchored)
            key.Append("|hair");

        if (facings != CustomMarkingSides.All)
            key.Append("|facings").Append(facings);

        if (share != Share.All)
            key.Append('|').Append(share);

        if (posed != null)
            key.Append('|').Append(posed.Trigger).Append('|').Append(posed.Number).Append('|').Append(posed.Index);

        var cutKey = key.ToString();
        if (_cut.TryGetValue(cutKey, out var known))
            return known;

        if (_cut.Count >= MaxCutArt)
            _cut.Clear();

        var reach = BodyReach;
        var orders = RigOrders(rig.Rig);
        var limbs = rig.Rig.Parts.Count;
        var torso = BodyRigPose.Carrier(rig.Rig, BodyRigAnchorSlot.Back, -1);
        var head = BodyRigPose.Carrier(rig.Rig, BodyRigAnchorSlot.Hair, -1);
        // Art there lies turned as the hair is, so what its pixels move by is turned back.
        var hairAnchor = anchored ? rig.Rig.GetAnchor(BodyRigAnchorSlot.Hair) : null;
        var hairFrame = anchored ? posed?.Frame.GetAnchor(BodyRigAnchorSlot.Hair) : null;
        var moves = posed?.Moves ?? (step > 0 ? rig.Baked.Looped[piece].Moves[step - 1] : null);
        return _cut[cutKey] = CutBy(marking.Hash, whole, Gone, moves == null ? null : Move);

        int PieceOf(int facing, int owner)
        {
            // Hair and the rest over the limbs go with the head, as in Move.
            var part = owner == CustomMarkingSections.None ? -1 : owner <= limbs ? orders[facing][owner - 1] : head;
            if (part < 0)
                return WholeBody;

            var at = looped.FindIndex(i => i != WholeBody && rig.Baked.Looped[i].Parts[part]);
            return at < 0 ? WholeBody : looped[at];
        }

        bool Gone(int facing, int x, int y)
        {
            if ((facings & 1 << facing) == 0)
                return true;

            var owner = sections[CustomMarkingSections.Index(facing, x, y, canvas)];
            if (PieceOf(facing, owner) != piece)
                return true;

            if (share != Share.All && (share == Share.Legs) != OnRigLeg(rig.Rig, orders, facing, owner))
                return true;

            if (owner == CustomMarkingSections.None)
                return reach || trim;

            return owner <= limbs ? !showing[orders[facing][owner - 1]] : extras[owner - 1 - limbs].Hidden;
        }

        (Vector2i, int) Move(int facing, int x, int y)
        {
            int owner = sections[CustomMarkingSections.Index(facing, x, y, canvas)];
            var part = owner == CustomMarkingSections.None ? torso : owner <= limbs ? orders[facing][owner - 1] : head;
            var by = part < 0 ? Vector2i.Zero : moves![part][facing];
            if (anchored && head >= 0)
            {
                var place = new BodyRigPlace();
                place.Add(hairAnchor, facing);
                place.Add(hairFrame, facing);
                var moved = place.Find(by - moves![head][facing]);
                by = new Vector2i((int) MathF.Round(moved.X), (int) MathF.Round(moved.Y));
            }

            return (by, owner);
        }
    }

    /// <summary>What to draw for a piece of a marking in each step of its loops, or frame of a body's animations, made when it first shows.</summary>
    private Func<int, BodyRigPosed?, Shown?> PosesOf(
        Entity<SpriteComponent?> sprite,
        CustomMarking marking,
        RSI whole,
        BodyRigVariant rig,
        int canvas,
        int piece,
        int facings,
        Share share)
    {
        var made = new Dictionary<(int, BodyRigPosed?), Shown?>();
        var evictions = _evictions;
        return (step, posed) =>
        {
            if (evictions != _evictions)
            {
                evictions = _evictions;
                made.Clear();
            }

            return made.TryGetValue((step, posed), out var known)
                ? known
                : made[(step, posed)] = ArtForRig(sprite, marking, whole, rig, canvas, piece, step, posed, facings, share);
        };
    }

    /// <summary>
    /// Where the mirror stands on a custom body in one facing, read off its torso and given on a marking's canvas.
    /// Null for a body with no torso drawn there.
    /// </summary>
    private static int? RigMirrorAxis(BodyRigVariant rig, int facing, int canvas)
    {
        var torso = rig.Rig.Parts.FindIndex(part => part.Kind == BodyRigKind.Torso);
        if (torso < 0)
            return null;

        var corner = RigCorner(rig, canvas);
        int? left = null;
        var right = 0;
        for (var x = 0; x < rig.Canvas; x++)
        {
            for (var y = 0; y < rig.Canvas; y++)
            {
                if (!BodyRigRules.Opaque(rig.Rig.Parts[torso], rig.Canvas, facing, x, y))
                    continue;

                left ??= x;
                right = x;
                break;
            }
        }

        return left + right - corner.X * 2;
    }

    /// <summary>Whether art moves with a custom body's hair anchor: 32 art on the hair, which lies in the human frame.</summary>
    private static bool IsHairAnchored(CustomMarkingPlacement placement, int canvas)
    {
        return placement == CustomMarkingPlacement.Hair && canvas == CustomMarkingRules.FrameSize;
    }

    /// <summary>Where a custom body's hair anchor takes art there in a facing, which is nowhere for art elsewhere.</summary>
    internal BodyRigPlace HairPlace(EntityUid uid, CustomMarkingPlacement placement, int canvas, int facing)
    {
        var place = new BodyRigPlace();
        if (IsHairAnchored(placement, canvas) && RigOf(uid) is { } rig)
            place.Add(rig.Rig.GetAnchor(BodyRigAnchorSlot.Hair), facing);

        return place;
    }

    /// <summary>
    /// Puts a marking's layer where it sits on a custom body, offset with the composites or at the hair anchor, and has
    /// it follow the body's animations.
    /// </summary>
    private void PlaceOnRig(
        Entity<SpriteComponent?> sprite,
        CustomMarking marking,
        int canvas,
        string key,
        int layer,
        RSI standing,
        Func<int, BodyRigPosed?, Shown?> poses,
        Func<Shown, RSI?> art,
        int piece,
        bool visible)
    {
        var gone = false;
        var offset = CanvasOffset(sprite.Owner, canvas);
        _sprite.LayerSetOffset(sprite, layer, offset);
        if (piece == WholeBody)
        {
            _bodyRig.FollowFrames(sprite.Owner, key, posed => Show(0, posed, Vector2.Zero));
        }
        else
        {
            _bodyRig.FollowLoop(sprite.Owner, key, piece, step => Show(step.Step, step.Posed, step.Move));
        }

        void Show(int step, BodyRigPosed? posed, Vector2 move)
        {
            if (!_sprite.LayerMapTryGet(sprite, key, out var index, false) || sprite.Comp![index] is not SpriteComponent.Layer shows)
                return;

            var shown = step == 0 && posed == null ? null : poses(step, posed);
            if (piece != WholeBody)
                _sprite.LayerSetOffset(sprite, index, offset + move);

            // A frame that moves all of it off the canvas leaves nothing to show.
            var rsi = shown == null ? standing : art(shown);
            if (gone != (rsi == null))
            {
                gone = rsi == null;
                _sprite.LayerSetVisible(sprite, index, visible && !gone);
            }

            if (rsi == null || shows.ActualRsi == rsi)
                return;

            // Another picture starts a layer over, and the marking's own animation goes on.
            NoteShown(rsi);
            var time = shows.AnimationTime;
            _sprite.LayerSetRsi(sprite, index, rsi, CustomMarkingResources.State);
            _sprite.LayerSetAnimationTime(sprite, index, time);
        }

        if (IsHairAnchored(marking.Placement, canvas))
            _bodyRig.AnchorLayer(sprite.Owner, key, BodyRigAnchorSlot.Hair);
    }
}
