namespace Content.Shared._WG.BodyRig;

/// <summary>Where a body's anatomy sits: at its anchor, or where its shape suggests while it has none.</summary>
public static class BodyRigAnatomy
{
    /// <summary>The human torso in the human frame, per facing: left, top, right and bottom, all inside.</summary>
    private static readonly UIBox2i[] HumanTorso = { new(10, 10, 20, 23), new(10, 10, 20, 23), new(11, 11, 19, 23), new(12, 11, 20, 23) };

    /// <summary>Where a human's art meets the body, per facing. Facing away there is none.</summary>
    private static readonly Dictionary<BodyRigAnchorSlot, Vector2i[]> HumanRoots = new()
    {
        [BodyRigAnchorSlot.Breasts] = new Vector2i[] { new(15, 14), new(15, 14), new(17, 15), new(14, 15) },
        [BodyRigAnchorSlot.Penis] = new Vector2i[] { new(15, 21), new(15, 21), new(17, 21), new(14, 21) },
        [BodyRigAnchorSlot.Vagina] = new Vector2i[] { new(15, 21), new(15, 21), new(15, 21), new(15, 21) },
    };

    /// <summary>How much wider than high a part is seen from the side for it to be a trunk that lies down.</summary>
    private const float Lying = 1.2f;

    private const int South = 0;
    private const int North = 1;
    private const int East = 2;
    private const int West = 3;

    /// <summary>The anchor of a body's anatomy: its own, or the one that goes for a body without it.</summary>
    public static BodyRigAnchor AnchorOf(BodyRigData rig, BodyRigAnchorSlot slot)
    {
        return rig.GetAnchor(slot) ?? Default(rig, slot);
    }

    /// <summary>The part anatomy is on by itself: breasts on the torso, the rest on the hindmost part that legs hang from.</summary>
    public static int DefaultPart(BodyRigData rig, BodyRigAnchorSlot slot)
    {
        var torso = rig.Parts.FindIndex(part => part.Kind == BodyRigKind.Torso);
        if (slot == BodyRigAnchorSlot.Breasts)
            return torso;

        var found = torso;
        var deepest = torso < 0 ? -1 : 0;
        foreach (var part in rig.Parts)
        {
            if (part.Parent < 0 || part.Parent >= rig.Parts.Count || !BodyRigRules.Can(part, BodyRigAbility.Moves))
                continue;

            // A foot hangs from its leg, which is nothing to be between.
            var on = rig.Parts[part.Parent];
            if (BodyRigRules.Can(on, BodyRigAbility.Moves))
                continue;

            var depth = DepthOf(rig, part.Parent);
            if (depth <= deepest)
                continue;

            deepest = depth;
            found = part.Parent;
        }

        return found;
    }

    /// <summary>How many parts a part hangs from.</summary>
    private static int DepthOf(BodyRigData rig, int part)
    {
        var depth = 0;
        // Parts not validated yet may form a ring.
        for (part = rig.Parts[part].Parent; part >= 0 && part < rig.Parts.Count && depth <= rig.Parts.Count; part = rig.Parts[part].Parent)
        {
            depth++;
        }

        return depth;
    }

    /// <summary>Where a body's anatomy sits while it has no anchor. Needs the body's art.</summary>
    public static BodyRigAnchor Default(BodyRigData rig, BodyRigAnchorSlot slot)
    {
        var anchor = new BodyRigAnchor { Slot = slot, Part = DefaultPart(rig, slot) };
        if (anchor.Part < 0)
            return anchor;

        var torso = rig.Parts[anchor.Part].Kind == BodyRigKind.Torso;
        if (BoundsOf(rig, anchor.Part, East) is { } side && (!torso || side.Width + 1 > (side.Height + 1) * Lying))
            Lie(rig, anchor);
        else
            Stand(rig, anchor);

        anchor.Clamp(rig.Canvas);
        return anchor;
    }

    /// <summary>On an upright torso: where a human has it, by the edges of the torso it is nearest to.</summary>
    private static void Stand(BodyRigData rig, BodyRigAnchor anchor)
    {
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (BoundsOf(rig, anchor.Part, f) is not { } box)
                continue;

            var human = HumanTorso[f];
            anchor.X[f] = f switch
            {
                East => box.Right - human.Right,
                West => box.Left - human.Left,
                _ => (box.Left + box.Right - human.Left - human.Right) / 2,
            } - rig.FrameX;
            anchor.Y[f] = (anchor.Slot == BodyRigAnchorSlot.Breasts ? box.Top - human.Top : box.Bottom - human.Bottom) - rig.FrameY;
        }
    }

    /// <summary>
    /// On a trunk that lies down: under its belly, towards the rear, where it shows from the side only, or under the tail,
    /// where it shows from behind.
    /// </summary>
    private static void Lie(BodyRigData rig, BodyRigAnchor anchor)
    {
        anchor.Draw = BodyRigDraw.Over;
        var root = HumanRoots[anchor.Slot];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var behind = anchor.Slot == BodyRigAnchorSlot.Vagina;
            anchor.Hides[f] = behind ? f != North : f is South or North;
            if (anchor.Hides[f] || BoundsOf(rig, anchor.Part, f) is not { } box)
                continue;

            if (behind)
            {
                anchor.View[f] = South + 1;
                var middle = (box.Left + box.Right) / 2;
                var from = box.Top + box.Height * 2 / 5;
                var at = from;
                // Below the tail if there is room; over it otherwise, as it would never be seen.
                while (at < box.Bottom && (IsCovered(rig, anchor.Part, f, middle, at) || IsCovered(rig, anchor.Part, f, middle, at + 1)))
                {
                    at++;
                }

                if (at >= box.Bottom)
                {
                    at = from;
                    anchor.Draw = BodyRigDraw.Top;
                }

                Put(rig, anchor, f, root[South], new Vector2i(middle, at));
                continue;
            }

            // The head is ahead, so the rear is the other way.
            var along = anchor.Slot == BodyRigAnchorSlot.Breasts ? 1f / 2 : 1f / 3;
            if (f == West)
                along = 1 - along;

            var x = box.Left + (int) MathF.Round(box.Width * along);
            if (anchor.Slot == BodyRigAnchorSlot.Breasts)
                anchor.Turn[f] = f == East ? 90 : 270;

            Put(rig, anchor, f, root[f], new Vector2i(x, BottomAt(rig, anchor.Part, f, x) ?? box.Bottom));
        }
    }

    /// <summary>Moves an anchor so that a point of the human frame is at a point of the canvas once it is turned.</summary>
    private static void Put(BodyRigData rig, BodyRigAnchor anchor, int facing, Vector2i from, Vector2i to)
    {
        var half = BodyRigRules.FrameSize / 2f - 0.5f;
        var turned = BodyRigPose.Turned(new System.Numerics.Vector2(from.X - half, from.Y - half), anchor.Turn[facing]);
        anchor.X[facing] = to.X - rig.FrameX - (int) MathF.Round(turned.X + half);
        anchor.Y[facing] = to.Y - rig.FrameY - (int) MathF.Round(turned.Y + half);
    }

    /// <summary>Whether a part isn't seen at a pixel, as it draws nothing there or another is drawn over it.</summary>
    private static bool IsCovered(BodyRigData rig, int part, int facing, int x, int y)
    {
        if (!BodyRigRules.Opaque(rig.Parts[part], rig.Canvas, facing, x, y))
            return true;

        var own = rig.Parts[part];
        for (var i = 0; i < rig.Parts.Count; i++)
        {
            var other = rig.Parts[i];
            var over = other.Depth[facing] != own.Depth[facing] ? other.Depth[facing] > own.Depth[facing]
                : other.Order[facing] != own.Order[facing] ? other.Order[facing] > own.Order[facing]
                : i > part;
            if (over && BodyRigRules.Opaque(other, rig.Canvas, facing, x, y))
                return true;
        }

        return false;
    }

    /// <summary>The lowest pixel of a part in a column.</summary>
    private static int? BottomAt(BodyRigData rig, int part, int facing, int x)
    {
        for (var y = rig.Canvas - 1; y >= 0; y--)
        {
            if (BodyRigRules.Opaque(rig.Parts[part], rig.Canvas, facing, x, y))
                return y;
        }

        return null;
    }

    /// <summary>The outermost pixels of a part in a facing, all inside; null where it draws nothing.</summary>
    private static UIBox2i? BoundsOf(BodyRigData rig, int part, int facing)
    {
        var (left, top, right, bottom) = (rig.Canvas, rig.Canvas, -1, -1);
        for (var y = 0; y < rig.Canvas; y++)
        {
            for (var x = 0; x < rig.Canvas; x++)
            {
                if (!BodyRigRules.Opaque(rig.Parts[part], rig.Canvas, facing, x, y))
                    continue;

                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x);
                bottom = Math.Max(bottom, y);
            }
        }

        return right < 0 ? null : new UIBox2i(left, top, right, bottom);
    }
}
