using System.Linq;
using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.RaceProtogen.Visor; // WOLFGATE(RaceProtogen)

namespace Content.Client._WG.CharacterStudio;

/// <summary>What a garment does on a part of a body.</summary>
public enum StudioDressing : byte
{
    Worn,

    /// <summary>Worn, but not in the facings where the part draws behind the body or over clothing.</summary>
    Partly,

    /// <summary>Worn, as another part does too: each has the whole cloth.</summary>
    Shared,

    /// <summary>The cloth of the garment's legs is wrapped around it.</summary>
    Wrapped,

    /// <summary>The garment has nothing on the human part this wears.</summary>
    Uncovered,

    /// <summary>It wears nothing, and clothing is cut away where it lies.</summary>
    Bare,

    /// <summary>It wears nothing, and clothing goes over it as if it weren't there.</summary>
    Under,

    /// <summary>It never draws with the body, so clothing can't reach it.</summary>
    Unreachable,
}

/// <summary>What the studio does to a body. Parts are told apart by index, so whatever moves them renumbers parents and anchors.</summary>
public static partial class StudioBody
{
    private const int MaxOrder = 255;

    /// <summary>The facing seen from behind, in a part's per-facing arrays.</summary>
    private const int North = 1;

    /// <summary>Whether two versions of a body have the same parts at the same indices, so what is kept by index still fits.</summary>
    public static bool SameParts(BodyRigData? a, BodyRigData? b)
    {
        if (a == null || b == null || a.Parts.Count != b.Parts.Count)
            return false;

        for (var i = 0; i < a.Parts.Count; i++)
        {
            if (a.Parts[i].Name != b.Parts[i].Name || a.Parts[i].Parent != b.Parts[i].Parent)
                return false;
        }

        return true;
    }

    /// <summary>Adds an empty part attached to another, drawn over what is there, and returns its index.</summary>
    public static int Add(BodyRigData body, int parent, string name)
    {
        var part = new BodyRigPart
        {
            Name = BodyRigRules.CleanName(name),
            Pixels = new byte[BodyRigRules.SheetBytes(body.Canvas)],
            Parent = body.Parts.Count == 0 ? -1 : Math.Clamp(parent, 0, body.Parts.Count - 1),
            Kind = body.Parts.Count == 0 ? BodyRigKind.Torso : BodyRigKind.None,
        };

        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            part.Order[f] = Math.Min(MaxOrder, body.Parts.Select(other => other.Order[f]).DefaultIfEmpty(-1).Max() + 1);
        }

        // What grows out of skin is skin, until it is told otherwise. So it is with a colour of its own.
        if (part.Parent >= 0 && body.Parts[part.Parent] is { Tint: BodyRigTint.Skin or BodyRigTint.Custom } skin)
            (part.Tint, part.Colour) = (skin.Tint, skin.Colour);

        part.WearAll(BodyRigRules.DefaultWear(part.Kind, part.Side));

        body.Parts.Add(part);
        return body.Parts.Count - 1;
    }

    /// <summary>A part and everything that hangs from it, the part first.</summary>
    public static List<int> Subtree(BodyRigData body, int index)
    {
        var parts = new List<int> { index };
        for (var i = 0; i < parts.Count; i++)
        {
            for (var p = 0; p < body.Parts.Count; p++)
            {
                if (body.Parts[p].Parent == parts[i] && !parts.Contains(p))
                    parts.Add(p);
            }
        }

        return parts;
    }

    /// <summary>A part with everything that hangs from it as a body of its own, to keep or to add to another.</summary>
    public static BodyRigData Extract(BodyRigData body, int index)
    {
        var parts = Subtree(body, index);
        var loose = new BodyRigData { Canvas = body.Canvas, FrameX = body.FrameX, FrameY = body.FrameY };
        foreach (var part in parts)
        {
            var copy = body.Parts[part].Clone();
            copy.Parent = part == index ? -1 : parts.IndexOf(copy.Parent);
            loose.Parts.Add(copy);
        }

        foreach (var anchor in body.Anchors)
        {
            if (!BodyRigRules.IsPartAnchor(anchor.Slot) || !parts.Contains(anchor.Part))
                continue;

            var copy = anchor.Clone();
            copy.Part = parts.IndexOf(anchor.Part);
            copy.Renumber(parts.IndexOf);
            loose.Anchors.Add(copy);
        }

        ExtractFrames(body, loose, parts);
        return loose;
    }

    /// <summary>
    /// Adds another body's parts to this one, over what is there, their frames in the same place and those attached
    /// to nothing attached to a part. A second torso or head becomes decoration. Returns where the first one went.
    /// </summary>
    /// <param name="caps">How much animation the body may have; by default what every account may.</param>
    /// <param name="leaders">For parts of the same body, the loop that each of theirs follows; its copy goes first, if that is there.</param>
    public static int Graft(BodyRigData body, BodyRigData loose, int parent, BodyRigCaps? caps = null, List<int>? leaders = null)
    {
        loose = StudioDocument.Copy(loose);
        var first = body.Parts.Count;
        var torso = BodyRigRules.Count(body, BodyRigKind.Torso) > 0;
        var head = BodyRigRules.Count(body, BodyRigKind.Head) > 0;
        var visor = WGVisorParts.Find(body) >= 0; // WOLFGATE(RaceProtogen): a second visor becomes a drawing
        Renumber(loose);
        Renumber(body);
        foreach (var part in loose.Parts)
        {
            part.Pixels = Shift(part.Pixels, loose.Canvas, body.Canvas, body.FrameX - loose.FrameX, body.FrameY - loose.FrameY);
            part.Parent = part.Parent >= 0 ? part.Parent + first : first == 0 ? -1 : Math.Clamp(parent, 0, first - 1);
            if (part.Kind == BodyRigKind.Torso && torso || part.Kind == BodyRigKind.Head && head)
                part.Kind = BodyRigKind.None;

            part.Visor &= !visor; // WOLFGATE(RaceProtogen)
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                part.Order[f] += first;
            }

            body.Parts.Add(part);
        }

        foreach (var anchor in loose.Anchors)
        {
            if (!BodyRigRules.IsPartAnchor(anchor.Slot))
                continue;

            anchor.Part += first;
            Regraft(body, loose, anchor, first);
            body.Anchors.Add(anchor);
        }

        GraftFrames(body, loose, first, caps ?? BodyRigCaps.Ordinary, leaders);
        return first;
    }

    /// <summary>
    /// Adds a species marking's parts right over the limb they belong on and attached to it, moved to where that limb
    /// is now. Returns the first of them.
    /// </summary>
    /// <param name="picked">The part picked, taken for the limb if it is one like it, or -1.</param>
    /// <param name="cut">Whether some of the art lies off the canvas.</param>
    public static int AddMarking(BodyRigData body, BodyRigMarking marking, int picked, out bool cut)
    {
        bool Fits(BodyRigPart part) => part.Kind == marking.Kind && part.Side == marking.Side;

        var limb = picked >= 0 && Fits(body.Parts[picked]) ? picked : body.Parts.FindIndex(Fits);
        var by = new Vector2i[BodyRigRules.Facings];
        for (var f = 0; f < by.Length; f++)
        {
            by[f] = new Vector2i(body.FrameX - marking.Loose.FrameX, body.FrameY - marking.Loose.FrameY);
            if (limb >= 0 && Bounds(body.Parts[limb].Pixels, body.Canvas, f) is { } now
                && Bounds(marking.Limb, marking.Loose.Canvas, f) is { } was)
            {
                by[f] += (now.TopLeft + now.BottomRight - was.TopLeft - was.BottomRight - by[f] * 2) / 2;
            }
        }

        // A body without any parts has none to put it on yet.
        var on = limb >= 0 ? limb : Math.Min(Math.Max(0, body.Parts.FindIndex(part => part.Kind == BodyRigKind.Torso)), body.Parts.Count - 1);

        var first = body.Parts.Count;
        var step = marking.Loose.Parts.Count + 1;
        var top = new int[BodyRigRules.Facings];
        Renumber(body);
        for (var f = 0; f < top.Length; f++)
        {
            foreach (var part in body.Parts)
            {
                part.Order[f] *= step;
            }

            top[f] = on >= 0 ? body.Parts[on].Order[f] : 0;
        }

        cut = false;
        foreach (var loose in marking.Loose.Parts)
        {
            var part = loose.Clone();
            part.Visor &= WGVisorParts.Find(body) < 0; // WOLFGATE(RaceProtogen): one visor for a body
            part.Parent = on;
            part.Pixels = Shift(loose.Pixels, marking.Loose.Canvas, body.Canvas, f => by[f]);
            cut |= BodyRigRules.OpaquePixels(part) < BodyRigRules.OpaquePixels(loose);
            for (var f = 0; f < top.Length; f++)
            {
                part.Order[f] = ++top[f];
            }

            body.Parts.Add(part);
        }

        Renumber(body);
        return first;
    }

    /// <summary>The box around what a sheet has in one facing, or null when that is nothing.</summary>
    public static UIBox2i? Bounds(byte[] sheet, int canvas, int facing)
    {
        int left = canvas, top = canvas, right = 0, bottom = 0;
        for (var y = 0; y < canvas; y++)
        {
            for (var x = 0; x < canvas; x++)
            {
                if (sheet[BodyRigRules.PixelIndex(canvas, facing, x, y) + 3] == 0)
                    continue;

                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x + 1);
                bottom = Math.Max(bottom, y + 1);
            }
        }

        return right == 0 ? null : new UIBox2i(left, top, right, bottom);
    }

    /// <summary>Whether another body's parts would lose art off this one's canvas, were they added to it.</summary>
    public static bool Outgrows(BodyRigData body, BodyRigData loose)
    {
        var by = new Vector2i(body.FrameX - loose.FrameX, body.FrameY - loose.FrameY);
        return Enumerable.Range(0, BodyRigRules.Facings).Any(f => loose.Parts.Exists(part => Leaves(part, loose.Canvas, body.Canvas, f, by)));
    }

    /// <summary>Whether some of a part's art in a facing would lie off a canvas, were it moved there.</summary>
    private static bool Leaves(BodyRigPart part, int from, int to, int facing, Vector2i by)
    {
        return Bounds(part.Pixels, from, facing) is { } bounds
               && (bounds.Left + by.X < 0 || bounds.Top + by.Y < 0 || bounds.Right + by.X > to || bounds.Bottom + by.Y > to);
    }

    /// <summary>Numbers the draw orders from 0 up in every facing, changing nothing about what draws over what.</summary>
    private static void Renumber(BodyRigData body)
    {
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var ordered = body.Parts.OrderBy(part => part.Order[f]).ToList();
            for (var i = 0; i < ordered.Count; i++)
            {
                ordered[i].Order[f] = i;
            }
        }
    }

    /// <summary>
    /// Adds a copy of a part and all that hangs from it, each right under the one it copies and set off from it, so
    /// that it can be seen and dragged from there. Returns the copy.
    /// </summary>
    /// <param name="name">What a copy is called, by what it copies.</param>
    public static int Duplicate(BodyRigData body, int index, Func<string, string> name, BodyRigCaps? caps = null)
    {
        var copies = AddCopies(body, index, name, caps);
        Move(body, copies, CopyOffset(body, copies));
        return copies[0];
    }

    /// <summary>
    /// Adds the twin of a part and all that hangs from it on the other side: art flipped, east and west swapped, left
    /// and right swapped. Returns the twin.
    /// </summary>
    /// <param name="name">What a twin is called, by what it mirrors.</param>
    public static int Mirror(BodyRigData body, int index, Func<string, string> name, BodyRigCaps? caps = null)
    {
        var twins = AddCopies(body, index, name, caps);
        foreach (var twin in twins)
        {
            var part = body.Parts[twin];
            part.Side = part.Side switch
            {
                BodyRigSide.Left => BodyRigSide.Right,
                BodyRigSide.Right => BodyRigSide.Left,
                _ => part.Side,
            };
            for (var s = 0; s < part.Wears.Length; s++)
            {
                part.Wears[s] = BodyRigRules.OtherSide(part.Wears[s]);
            }

            part.Pixels = MirrorPixels(part.Pixels, body);
            MirrorFrames(body, twin);
            (part.Depth[2], part.Depth[3]) = (part.Depth[3], part.Depth[2]);
            (part.Order[2], part.Order[3]) = (part.Order[3], part.Order[2]);
            foreach (var anchor in body.Anchors)
            {
                if (anchor.Part == twin)
                    Mirror(body, anchor);
            }

            part.Cloth.Mirror();
        }

        // Where a part was the near one it is the far one now, so its facings' orders were swapped above.
        Renumber(body);
        return twins[0];
    }

    /// <summary>
    /// Adds a copy of a part and all that hangs from it, each drawn right under the one it copies. Returns the copies,
    /// the part's first.
    /// </summary>
    private static List<int> AddCopies(BodyRigData body, int index, Func<string, string> name, BodyRigCaps? caps)
    {
        var originals = Subtree(body, index);
        var parent = body.Parts[index].Parent;
        var leaders = body.Animations
            .Where(loop => loop.Trigger == BodyRigTrigger.Loop && originals.Contains(loop.Part))
            .Select(loop => loop.Follows)
            .ToList();
        var first = Graft(body, Extract(body, index), parent, caps, leaders);
        body.Parts[first].Parent = parent;
        var copies = Enumerable.Range(first, originals.Count).ToList();
        Renumber(body);
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            foreach (var part in body.Parts)
            {
                part.Order[f] = part.Order[f] * 2 + 1;
            }

            for (var i = 0; i < copies.Count; i++)
            {
                body.Parts[copies[i]].Order[f] = body.Parts[originals[i]].Order[f] - 1;
            }
        }

        Renumber(body);
        foreach (var copy in copies)
        {
            body.Parts[copy].Name = BodyRigRules.CleanName(name(body.Parts[copy].Name));
        }

        return copies;
    }

    /// <summary>
    /// A move in one facing as every facing sees it: the opposite one sees it mirrored, and from a quarter turn away
    /// only its height can be seen.
    /// </summary>
    public static Vector2i Seen(Vector2i by, int from, int facing)
    {
        return facing == from ? by : facing == (from ^ 1) ? new Vector2i(-by.X, by.Y) : new Vector2i(0, by.Y);
    }

    /// <summary>Moves parts by so many pixels in each facing, with the items they hold and the gear on them.</summary>
    public static void Move(BodyRigData body, List<int> parts, Vector2i[] by)
    {
        foreach (var index in parts)
        {
            body.Parts[index].Pixels = BodyRigPose.Shift(body.Parts[index].Pixels, body.Canvas, by);
            MoveAnchors(body, index, by);
            MoveRedrawn(body, index, by);
        }
    }

    /// <summary>Moves where a part holds items and carries gear, and the anatomy placed on it.</summary>
    public static void MoveAnchors(BodyRigData body, int index, Vector2i[] by)
    {
        // A part with no anchor holds items where a human's hand does, so they are moved from there.
        if (BodyRigRules.TakesAnchor(body.Parts[index], BodyRigAnchorSlot.Hand))
            Anchor(body, BodyRigAnchorSlot.Hand, index);

        foreach (var anchor in body.Anchors)
        {
            if (anchor.Part != index)
                continue;

            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                anchor.X[f] += by[f].X;
                anchor.Y[f] += by[f].Y;
            }

            anchor.Clamp(body.Canvas);
        }
    }

    /// <summary>How far a copy is set off from what it copies: down and away from the torso, where the canvas has room.</summary>
    private static Vector2i[] CopyOffset(BodyRigData body, List<int> parts)
    {
        var facings = Enumerable.Range(0, BodyRigRules.Facings);
        var height = new[] { 2, -2 }.FirstOrDefault(dy => facings.All(f => Fits(body, parts, f, new Vector2i(0, dy))));
        var torso = body.Parts.FindIndex(part => part.Kind == BodyRigKind.Torso);
        var offset = new Vector2i[BodyRigRules.Facings];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            offset[f] = new Vector2i(0, height);
            if (f > 1 || torso < 0 || Centre(body, torso, f) is not { } middle || Centre(body, parts[0], f) is not { } centre)
                continue;

            var aside = new Vector2i(MathF.Sign(MathF.Round(centre.X - middle.X)), height);
            if (Fits(body, parts, f, aside))
                offset[f] = aside;
        }

        return offset;
    }

    /// <summary>Whether parts can be moved in a facing without losing any of their art off the canvas.</summary>
    private static bool Fits(BodyRigData body, List<int> parts, int facing, Vector2i by)
    {
        return !parts.Exists(index => Leaves(body.Parts[index], body.Canvas, body.Canvas, facing, by));
    }

    /// <summary>
    /// Flips every facing left to right about the middle of the body. South and north stay in place; east and west
    /// trade places, since a mirrored part seen from the east looks like the original seen from the west.
    /// </summary>
    private static byte[] MirrorPixels(byte[] pixels, BodyRigData body)
    {
        var canvas = body.Canvas;
        var mirrored = new byte[pixels.Length];
        int[] from = { 0, 1, 3, 2 };
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            // The front and back of a human are an odd number of pixels wide, about column 15 of the frame; the two
            // side views mirror each other about the frame's middle.
            var axis = body.FrameX * 2 + BodyRigRules.FrameSize - (f < 2 ? 2 : 1);
            for (var y = 0; y < canvas; y++)
            {
                for (var x = 0; x < canvas; x++)
                {
                    if (axis - x >= 0 && axis - x < canvas)
                        Array.Copy(pixels, BodyRigRules.PixelIndex(canvas, from[f], axis - x, y), mirrored, BodyRigRules.PixelIndex(canvas, f, x, y), 4);
                }
            }
        }

        return mirrored;
    }

    /// <summary>Takes a part away; what hung from it hangs from its parent.</summary>
    public static void Remove(BodyRigData body, int index)
    {
        var parent = body.Parts[index].Parent;
        RemoveFromFrames(body, index);
        body.Parts.RemoveAt(index);
        foreach (var part in body.Parts)
        {
            if (part.Parent == index)
                part.Parent = parent;

            if (part.Parent > index)
                part.Parent--;
        }

        body.Anchors.RemoveAll(a => a.Part == index);
        foreach (var anchor in body.Anchors)
        {
            if (anchor.Part > index)
                anchor.Part--;

            anchor.Renumber(part => part == index ? -1 : part > index ? part - 1 : part);
        }
    }

    /// <summary>Twice how far the middle of the human frame is from the left of the canvas, which twins are flipped about.</summary>
    private static int Axis(BodyRigData body)
    {
        return body.FrameX * 2 + BodyRigRules.FrameSize;
    }

    /// <summary>Flips an anchor about the middle of the human frame, which needn't be the canvas'.</summary>
    private static void Mirror(BodyRigData body, BodyRigAnchor anchor)
    {
        anchor.Mirror(Axis(body));
        anchor.Clamp(body.Canvas);
    }

    private static void MoveBoxes(BodyRigAnchor anchor, int dx, int dy, int canvas)
    {
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            anchor.Boxes[f] = anchor.Boxes[f].Moved(dx, dy, canvas);
        }
    }

    /// <summary>Has an anchor of parts added to a body fit its canvas and name its parts.</summary>
    private static void Regraft(BodyRigData body, BodyRigData loose, BodyRigAnchor anchor, int first)
    {
        anchor.Renumber(part => part + first);
        MoveBoxes(anchor, body.FrameX - loose.FrameX, body.FrameY - loose.FrameY, body.Canvas);
        anchor.Clamp(body.Canvas);
    }

    /// <summary>Whether a part is only a drawing on another, so that it can become part of that one's art.</summary>
    public static bool CanMerge(BodyRigData body, int index)
    {
        // WOLFGATE(RaceProtogen): merging a visor would take it off the body without a word
        return body.Parts[index] is { Kind: BodyRigKind.None, Mount.Length: 0, Abilities: BodyRigAbility.None, Parent: >= 0, Visor: false }
               && !body.Animations.Exists(animation => animation.Part == index);
    }

    /// <summary>Whether merging a part gives the one it is attached to the colours of now, as they take theirs from different places.</summary>
    public static bool MergeFixesColours(BodyRigData body, int index)
    {
        var part = body.Parts[index];
        var onto = body.Parts[part.Parent];
        return part.Tint != onto.Tint || part.Tint == BodyRigTint.Custom && part.Colour != onto.Colour;
    }

    /// <summary>Whether merging a part moves it behind or in front of the body or what is worn, as it takes the other's place there.</summary>
    public static bool MergeMovesDepth(BodyRigData body, int index)
    {
        var part = body.Parts[index];
        return !part.Depth.SequenceEqual(body.Parts[part.Parent].Depth);
    }

    /// <summary>
    /// Draws a part into the art of the one it is attached to, standing and in every frame that changes either, and takes
    /// it away. What hung from it hangs from that one. Returns that one's index.
    /// </summary>
    public static int Merge(BodyRigData body, int index, Color skin, Color eyes)
    {
        var parent = body.Parts[index].Parent;
        var onto = body.Parts[parent];
        var source = body;
        if (MergeFixesColours(body, index))
        {
            source = BodyRigRules.Tint(body, skin, eyes);
            onto.Tint = BodyRigTint.None;
        }

        for (var a = 0; a < body.Animations.Count; a++)
        {
            for (var f = 0; f < body.Animations[a].Frames.Count; f++)
            {
                var frame = body.Animations[a].Frames[f];
                if (frame.Get(index) != null || frame.Get(parent)?.Pixels != null)
                    frame.Ensure(parent).Pixels = Together(BodyRigPose.Apply(source, source.Animations[a].Frames[f]), index, parent);
            }
        }

        onto.Pixels = Together(source, index, parent);
        foreach (var anchor in body.Anchors.Concat(Frames(body).SelectMany(frame => frame.Anchors)))
        {
            if (anchor.Part == index)
                anchor.Part = parent;

            anchor.Renumber(part => part == index ? parent : part);
        }

        Remove(body, index);
        return parent > index ? parent - 1 : parent;
    }

    /// <summary>The art of two parts as one sheet, the one that draws first in a facing under the other.</summary>
    private static byte[] Together(BodyRigData body, int a, int b)
    {
        var sheet = new byte[BodyRigRules.SheetBytes(body.Canvas)];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var parts = new List<int> { a, b };
            parts.Sort((x, y) => (body.Parts[x].Depth[f], body.Parts[x].Order[f], x).CompareTo((body.Parts[y].Depth[f], body.Parts[y].Order[f], y)));
            BodyRigBaker.Composite(body, parts, f, sheet);
        }

        return sheet;
    }

    /// <summary>Whether a part can be attached to another: not to itself or to what hangs from it.</summary>
    public static bool CanAttach(BodyRigData body, int index, int parent)
    {
        return !BodyRigLoops.IsUnder(body, parent, index);
    }

    /// <summary>
    /// Moves a part beside another in the list and in what draws over what: under it before its row, over it after.
    /// Decoration goes to the other's depth for that. A limb keeps its own, which its clothing needs. Returns its new index.
    /// </summary>
    public static int Place(BodyRigData body, int index, int beside, bool over)
    {
        var part = body.Parts[index];
        var other = body.Parts[beside];
        Renumber(body);
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (part.Kind == BodyRigKind.None)
                part.Depth[f] = other.Depth[f];

            if (part.Depth[f] != other.Depth[f])
                continue;

            foreach (var each in body.Parts)
            {
                each.Order[f] *= 2;
            }

            part.Order[f] = other.Order[f] + (over ? 1 : -1);
        }

        Renumber(body);
        return Reorder(body, index, over ? beside + 1 : beside);
    }

    /// <summary>Moves a part to another place in the list and returns its new index.</summary>
    /// <param name="to">The index it goes before, counted with the part still in its place.</param>
    public static int Reorder(BodyRigData body, int index, int to)
    {
        var order = Enumerable.Range(0, body.Parts.Count).Where(i => i != index).ToList();
        order.Insert(Math.Clamp(to > index ? to - 1 : to, 0, order.Count), index);
        var parts = new List<BodyRigPart>(body.Parts);
        for (var i = 0; i < order.Count; i++)
        {
            body.Parts[i] = parts[order[i]];
        }

        foreach (var part in body.Parts)
        {
            part.Parent = order.IndexOf(part.Parent);
        }

        foreach (var anchor in body.Anchors)
        {
            anchor.Part = order.IndexOf(anchor.Part);
            anchor.Renumber(order.IndexOf);
        }

        ReorderFrames(body, order);
        return order.IndexOf(index);
    }

    /// <summary>
    /// Changes the canvas size, keeping every part's art where it was relative to the frame. Growing puts the
    /// frame at the bottom middle, where a human stands; shrinking keeps what lies inside the frame.
    /// </summary>
    public static void Resize(BodyRigData body, int canvas)
    {
        if (canvas == body.Canvas)
            return;

        var growing = canvas > body.Canvas;
        var frameX = growing ? (canvas - BodyRigRules.FrameSize) / 2 : 0;
        var frameY = growing ? canvas - BodyRigRules.FrameSize : 0;
        foreach (var part in body.Parts)
        {
            part.Pixels = Shift(part.Pixels, body.Canvas, canvas, frameX - body.FrameX, frameY - body.FrameY);
        }

        ResizeFrames(body, canvas, frameX - body.FrameX, frameY - body.FrameY);
        foreach (var anchor in body.Anchors)
        {
            MoveBoxes(anchor, frameX - body.FrameX, frameY - body.FrameY, canvas);
            anchor.Clamp(canvas);
        }

        body.Canvas = canvas;
        body.FrameX = frameX;
        body.FrameY = frameY;
    }

    /// <summary>Moves the human frame over the canvas, staying inside it.</summary>
    public static void MoveFrame(BodyRigData body, int x, int y)
    {
        body.FrameX = Math.Clamp(x, 0, body.Canvas - BodyRigRules.FrameSize);
        body.FrameY = Math.Clamp(y, 0, body.Canvas - BodyRigRules.FrameSize);
    }

    /// <summary>Copies a sheet of one canvas into a sheet of another, each facing moved by an offset.</summary>
    private static byte[] Shift(byte[] pixels, int from, int to, int dx, int dy)
    {
        return Shift(pixels, from, to, _ => new Vector2i(dx, dy));
    }

    private static byte[] Shift(byte[] pixels, int from, int to, Func<int, Vector2i> by)
    {
        var shifted = new byte[BodyRigRules.SheetBytes(to)];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var y = 0; y < from; y++)
            {
                for (var x = 0; x < from; x++)
                {
                    var tx = x + by(f).X;
                    var ty = y + by(f).Y;
                    if (tx < 0 || ty < 0 || tx >= to || ty >= to)
                        continue;

                    Array.Copy(pixels, BodyRigRules.PixelIndex(from, f, x, y), shifted, BodyRigRules.PixelIndex(to, f, tx, ty), 4);
                }
            }
        }

        return shifted;
    }

    /// <summary>Gives a part a kind, and takes from it what that kind can't have.</summary>
    public static void SetKind(BodyRigData body, int index, BodyRigKind kind)
    {
        var part = body.Parts[index];
        Reclothe(part, kind, part.Side);
        // Seen from behind, a tail is over the back and what is worn on it, as a species' is.
        if (kind == BodyRigKind.Tail && part.Kind != BodyRigKind.Tail && part.Depth[North] == BodyRigDepth.Body)
            part.Depth[North] = BodyRigDepth.Front;
        else if (kind != BodyRigKind.Tail && part.Kind == BodyRigKind.Tail && part.Depth[North] == BodyRigDepth.Front)
            part.Depth[North] = BodyRigDepth.Body;

        part.Kind = kind;
        if (!BodyRigRules.TakesAbilities(kind))
            part.Abilities &= BodyRigAbility.Wing;

        part.Visor &= WGVisorParts.CanBe(part); // WOLFGATE(RaceProtogen): only a decoration is a visor

        DropStrayAnchors(body);
    }

    public static void SetSide(BodyRigData body, int index, BodyRigSide side)
    {
        var part = body.Parts[index];
        Reclothe(part, part.Kind, side);
        part.Side = side;
    }

    /// <summary>A part about to be another kind or side wears that one's clothing, where it wore its own one's.</summary>
    private static void Reclothe(BodyRigPart part, BodyRigKind kind, BodyRigSide side)
    {
        var old = BodyRigRules.DefaultWear(part.Kind, part.Side);
        var wear = BodyRigRules.DefaultWear(kind, side);
        for (var s = 0; s < part.Wears.Length; s++)
        {
            if (part.Wears[s] == old)
                part.Wears[s] = wear;
        }
    }

    /// <summary>What a garment does on a part.</summary>
    public static StudioDressing Dressing(BodyRigData body, int index, int slot)
    {
        var part = body.Parts[index];
        if (Array.TrueForAll(part.Depth, depth => depth != BodyRigDepth.Body))
            return StudioDressing.Unreachable;

        var wear = part.Wears[slot];
        if (wear == BodyRigWear.None)
            return StudioDressing.Bare;

        if (wear == BodyRigWear.Under)
            return StudioDressing.Under;

        if (!BodyRigRules.Covers(slot, wear))
            return StudioDressing.Uncovered;

        if (wear == BodyRigWear.Wrap)
            return StudioDressing.Wrapped;

        if (Twin(body, index, slot) >= 0)
            return StudioDressing.Shared;

        return Array.TrueForAll(part.Depth, depth => depth == BodyRigDepth.Body) ? StudioDressing.Worn : StudioDressing.Partly;
    }

    /// <summary>Another part that wears the same cloth, or -1.</summary>
    public static int Twin(BodyRigData body, int index, int slot)
    {
        var part = body.Parts[index];
        return body.Parts.FindIndex(other => other != part && other.Wears[slot] == part.Wears[slot]
                                             && Array.Exists(other.Depth, depth => depth == BodyRigDepth.Body));
    }

    /// <summary>
    /// Dresses a part in every garment at once, and the hands and feet on it with it: those of the limb it is dressed
    /// as, or none when it goes bare or under.
    /// </summary>
    public static void Dress(BodyRigData body, int index, BodyRigWear wear)
    {
        body.Parts[index].WearAll(wear);
        BodyRigWear? tips = wear switch
        {
            BodyRigWear.LArm => BodyRigWear.LHand,
            BodyRigWear.RArm => BodyRigWear.RHand,
            BodyRigWear.LLeg => BodyRigWear.LFoot,
            BodyRigWear.RLeg => BodyRigWear.RFoot,
            BodyRigWear.None or BodyRigWear.Under => wear,
            _ => null,
        };

        if (tips is not { } worn)
            return;

        foreach (var tip in Tips(body, index))
        {
            body.Parts[tip].WearAll(worn);
        }
    }

    /// <summary>Dresses a part, and the hands and feet on it, as a human's of their kind and side.</summary>
    public static void DressByKind(BodyRigData body, int index)
    {
        foreach (var part in Tips(body, index).Append(index))
        {
            body.Parts[part].WearAll(BodyRigRules.DefaultWear(body.Parts[part].Kind, body.Parts[part].Side));
        }
    }

    /// <summary>Dresses every part as a human's of its kind and side. Decoration stays as it is.</summary>
    public static void DressAll(BodyRigData body)
    {
        foreach (var part in body.Parts)
        {
            if (part.Kind != BodyRigKind.None)
                part.WearAll(BodyRigRules.DefaultWear(part.Kind, part.Side));
        }
    }

    /// <summary>What a part and the hands and feet on it wear in every garment, if they are dressed as one.</summary>
    public static BodyRigWear? DressedAs(BodyRigData body, int index)
    {
        return MixedGarments(body.Parts[index]).Count == 0 && OddTips(body, index).Count == 0 ? MainWear(body.Parts[index]) : null;
    }

    /// <summary>The hands and feet on a part that dressing it as it is now would change.</summary>
    public static List<int> OddTips(BodyRigData body, int index)
    {
        var copy = StudioDocument.Copy(body);
        Dress(copy, index, MainWear(body.Parts[index]));
        return Tips(body, index).FindAll(i => !copy.Parts[i].Wears.SequenceEqual(body.Parts[i].Wears));
    }

    /// <summary>The garments to tell apart on a part that wears them differently, none if it doesn't.</summary>
    public static List<int> MixedGarments(BodyRigPart part)
    {
        var garments = Garments(part);
        return garments.Exists(s => part.Wears[s] != part.Wears[garments[0]]) ? garments : new List<int>();
    }

    /// <summary>
    /// Dresses a part in one garment. What wraps it does so in every garment that can, as the part would be naked in
    /// a suit that hides the uniform wrapped around it.
    /// </summary>
    public static void DressGarment(BodyRigPart part, int slot, BodyRigWear wear)
    {
        part.Wears[slot] = wear;
        if (wear != BodyRigWear.Wrap || !BodyRigRules.Covers(slot, wear))
            return;

        for (var s = 0; s < part.Wears.Length; s++)
        {
            if (BodyRigRules.Covers(s, wear))
                part.Wears[s] = wear;
        }
    }

    private static BodyRigWear MainWear(BodyRigPart part)
    {
        return part.Wears[Garments(part)[0]];
    }

    /// <summary>The garments that have something for a part of its kind or as it is dressed, or that it goes under; all if none do.</summary>
    private static List<int> Garments(BodyRigPart part)
    {
        var usual = BodyRigRules.DefaultWear(part.Kind, part.Side);
        var all = Enumerable.Range(0, part.Wears.Length).ToList();
        var some = all.FindAll(s =>
            part.Wears[s] == BodyRigWear.Under || BodyRigRules.Covers(s, usual) || BodyRigRules.Covers(s, part.Wears[s]));
        return some.Count > 0 ? some : all;
    }

    /// <summary>The hands and feet that end a limb: those that hang from it with no other limb in between.</summary>
    private static List<int> Tips(BodyRigData body, int index)
    {
        return Enumerable.Range(0, body.Parts.Count)
            .Where(i => body.Parts[i].Kind is BodyRigKind.Hand or BodyRigKind.Foot && BodyRigRules.Bearer(body, i) == index)
            .ToList();
    }

    /// <summary>The middle of all that is drawn in a facing, at the height of the canvas' own; null for nothing.</summary>
    public static Vector2? Middle(BodyRigData body, int facing)
    {
        int left = body.Canvas, right = 0;
        foreach (var part in body.Parts)
        {
            if (Bounds(part.Pixels, body.Canvas, facing) is not { } bounds)
                continue;

            left = Math.Min(left, bounds.Left);
            right = Math.Max(right, bounds.Right);
        }

        return right == 0 ? null : new Vector2((left + right) / 2, body.Canvas / 2f);
    }

    public static void SetAbility(BodyRigData body, int index, BodyRigAbility ability, bool on)
    {
        var part = body.Parts[index];
        part.Abilities = on ? part.Abilities | ability : part.Abilities & ~ability;
        DropStrayAnchors(body);
    }

    /// <summary>Gives a part a gear mount of a type, or none, with the gear in the middle of the part's art.</summary>
    public static void SetMount(BodyRigData body, int index, string type)
    {
        body.Parts[index].Mount = type;
        if (BodyRigRules.TakesAnchor(body.Parts[index], BodyRigAnchorSlot.Mount) && body.GetAnchor(BodyRigAnchorSlot.Mount, index) == null)
            CentreMount(body, index);

        DropStrayAnchors(body);
    }

    private static void CentreMount(BodyRigData body, int index)
    {
        var anchor = Anchor(body, BodyRigAnchorSlot.Mount, index);
        var frame = new Vector2(body.FrameX, body.FrameY) + new Vector2(BodyRigRules.FrameSize, BodyRigRules.FrameSize) / 2;
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var offset = (Centre(body, index, f) ?? frame) - frame;
            anchor.X[f] = (int) MathF.Round(offset.X);
            anchor.Y[f] = (int) MathF.Round(offset.Y);
        }
    }

    /// <summary>A part's anchors go with its ability to hold and its gear mount.</summary>
    private static void DropStrayAnchors(BodyRigData body)
    {
        bool IsStray(BodyRigAnchor a) => BodyRigRules.IsPartAnchor(a.Slot) && !BodyRigRules.TakesAnchor(body.Parts[a.Part], a.Slot);

        body.Anchors.RemoveAll(IsStray);
        foreach (var frame in Frames(body))
        {
            frame.Anchors.RemoveAll(IsStray);
        }
    }

    /// <summary>The anchor for a slot, a held item or a gear mount, added if the body has none.</summary>
    /// <param name="kind">The items it is for. One for a kind starts as the one for all.</param>
    public static BodyRigAnchor Anchor(BodyRigData body, BodyRigAnchorSlot slot, int part, BodyRigItemKind kind = BodyRigItemKind.Any)
    {
        if (body.GetAnchor(slot, part, kind) is { } anchor)
            return anchor;

        if (kind != BodyRigItemKind.Any)
        {
            anchor = body.GetAnchor(slot, part)?.Clone() ?? new BodyRigAnchor { Slot = slot, Part = part };
            anchor.Kind = kind;
            body.Anchors.Add(anchor);
            return anchor;
        }

        if (BodyRigRules.IsUnderwear(slot))
            part = BodyRigRules.GarmentPart(body, slot);

        // Anatomy is moved from where it goes by itself.
        anchor = BodyRigRules.IsAnatomy(slot) ? BodyRigAnatomy.Default(body, slot) : new BodyRigAnchor { Slot = slot, Part = part };
        body.Anchors.Add(anchor);
        return anchor;
    }

    /// <summary>What a frame does to an item, added if it does nothing. What it does to a kind starts as what it does to all.</summary>
    public static BodyRigAnchor FrameAnchor(BodyRigFrame frame, BodyRigAnchorSlot slot, int part, BodyRigItemKind kind)
    {
        if (kind == BodyRigItemKind.Any || frame.GetAnchor(slot, part, kind) != null || frame.GetAnchor(slot, part) is not { } all)
            return frame.EnsureAnchor(slot, part, kind);

        var added = all.Clone();
        added.Kind = kind;
        frame.Anchors.Add(added);
        return added;
    }

    /// <summary>Where the middle of a part's art is in a facing, in pixels; null when it draws nothing there.</summary>
    public static Vector2? Centre(BodyRigData body, int index, int facing)
    {
        long sumX = 0, sumY = 0, count = 0;
        for (var y = 0; y < body.Canvas; y++)
        {
            for (var x = 0; x < body.Canvas; x++)
            {
                if (!BodyRigRules.Opaque(body.Parts[index], body.Canvas, facing, x, y))
                    continue;

                sumX += x;
                sumY += y;
                count++;
            }
        }

        return count == 0 ? null : new Vector2(sumX / (float) count + 0.5f, sumY / (float) count + 0.5f);
    }
}
