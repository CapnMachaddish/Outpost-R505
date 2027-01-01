namespace Content.Shared._WG.BodyRig;

/// <summary>A body as it is shown: which parts it has, the way it faces, the frame it is in and the steps of its loops.</summary>
/// <param name="Steps">The step each of <paramref name="Looped"/> shows, 0 at rest.</param>
public readonly record struct BodyRigStance(
    BodyRigData Rig,
    bool[] Showing,
    int Facing,
    BodyRigFrame? Frame = null,
    IReadOnlyList<BodyRigLooped>? Looped = null,
    int[]? Steps = null)
{
    /// <summary>The frames of the loops that show one and carry a part.</summary>
    public IEnumerable<BodyRigFrame> LoopsOn(int part)
    {
        for (var i = 0; Looped != null && Steps != null && part >= 0 && i < Looped.Count; i++)
        {
            if (Looped[i].Parts[part] && Steps[i] > 0)
                yield return Looped[i].Frames[Steps[i] - 1];
        }
    }
}

/// <summary>
/// Which of a body's anchors an item goes by as the body is shown, the part that carries it, and where that has it. All that
/// decides whether a weapon is seen is here and in <see cref="BodyRigPlace.Of"/>.
/// </summary>
public readonly record struct BodyRigSeat(BodyRigAnchor Anchor, int Carrier, BodyRigPlace Place)
{
    /// <param name="anchor">The anchor of its slot, or of the part that holds it.</param>
    /// <param name="oneHanded">What a weapon in both hands would be in one.</param>
    /// <param name="art">What shows of it from a side; null for what isn't an item of its own.</param>
    public static BodyRigSeat Of(
        BodyRigStance body,
        BodyRigAnchor anchor,
        BodyRigItemKind kind,
        BodyRigItemKind oneHanded = BodyRigItemKind.Any,
        Func<int, BodyRigItemArt>? art = null)
    {
        var carrier = BodyRigPose.Carrier(body.Rig, anchor.Slot, anchor.Part);
        var place = Seen(PlaceOf(body, anchor, carrier, kind), art);
        // A weapon taken in both hands that shows only one on it is held by that, and not between them. A place without a box
        // doesn't go by its hands.
        if (kind != BodyRigItemKind.WieldedWeapon
            || !place.Box.IsSet
            || art?.Invoke(place.Side(body.Facing)).OnlyHand is not { } hand
            || HandAnchor(body.Rig, body.Showing, hand, oneHanded, anchor.Part) is not { } single)
        {
            return new BodyRigSeat(anchor, carrier, place);
        }

        var by = BodyRigPose.Carrier(body.Rig, single.Slot, single.Part);
        var held = PlaceOf(body, single, by, oneHanded);
        if (!held.Box.IsSet)
            return new BodyRigSeat(anchor, carrier, place);

        // Whether it is seen stays with the anchor it has: each could hide it where the other shows it.
        held.Hidden = place.Hidden;
        return new BodyRigSeat(single, by, Seen(held, art));
    }

    private static BodyRigPlace PlaceOf(BodyRigStance body, BodyRigAnchor anchor, int carrier, BodyRigItemKind kind)
    {
        var anchors = new List<BodyRigAnchor?> { anchor, FrameAnchor(body.Frame, anchor, kind) };
        var all = BodyRigFit.IsWeapon(kind)
            ? new List<BodyRigAnchor?> { body.Rig.GetAnchor(anchor.Slot, anchor.Part), FrameAnchor(body.Frame, anchor) }
            : null;
        foreach (var frame in body.LoopsOn(carrier))
        {
            anchors.Add(FrameAnchor(frame, anchor, kind));
            all?.Add(FrameAnchor(frame, anchor));
        }

        return BodyRigPlace.Of(body.Rig, anchor.Slot, body.Facing, anchors, all);
    }

    /// <summary>
    /// A place whose item shows a side it has a picture of: without one of the side asked for that is the facing's own,
    /// which isn't flipped for the other.
    /// </summary>
    private static BodyRigPlace Seen(BodyRigPlace place, Func<int, BodyRigItemArt>? art)
    {
        if (art != null && place.View > 0 && art(place.View - 1).Points.Count == 0)
            (place.View, place.Flip) = (0, false);

        return place;
    }

    /// <summary>What a frame does to the item of an anchor. A frame doesn't say which part carries anatomy or a garment.</summary>
    /// <param name="kind">Which of the slot's items it is.</param>
    public static BodyRigAnchor? FrameAnchor(BodyRigFrame? frame, BodyRigAnchor anchor, BodyRigItemKind kind = BodyRigItemKind.Any)
    {
        return frame?.AnchorFor(anchor.Slot, BodyRigRules.IsPartAnchor(anchor.Slot) ? anchor.Part : -1, kind);
    }

    /// <summary>
    /// The anchor of a slot or a part, with one that moves nothing made up for a body that has animations: what is
    /// worn there still moves with the part it is on.
    /// </summary>
    public static BodyRigAnchor? AnchorOf(BodyRigData rig, BodyRigAnchorSlot slot, int part = -1, BodyRigItemKind kind = BodyRigItemKind.Any)
    {
        return rig.AnchorFor(slot, part, kind) ?? (rig.Animations.Count > 0 ? new BodyRigAnchor { Slot = slot, Part = part } : null);
    }

    /// <summary>
    /// The anchor of a holding part on a side: of the one that has the item, if it is on that, or else of the first that
    /// shows and has one. A hand before it holds items where a human's does.
    /// </summary>
    /// <param name="holder">The part that has the item, or -1.</param>
    public static BodyRigAnchor? HandAnchor(BodyRigData rig, bool[] showing, BodyRigSide side, BodyRigItemKind kind, int holder = -1)
    {
        if (holder >= 0 && holder < rig.Parts.Count && rig.Parts[holder].Side == side)
            return AnchorOf(rig, BodyRigAnchorSlot.Hand, holder, kind);

        for (var i = 0; i < rig.Parts.Count; i++)
        {
            if (!showing[i] || rig.Parts[i].Side != side || !BodyRigRules.Can(rig.Parts[i], BodyRigAbility.Holds))
                continue;

            if (rig.AnchorFor(BodyRigAnchorSlot.Hand, i, kind) != null || rig.Parts[i].Kind == BodyRigKind.Hand && side != BodyRigSide.Middle)
                return AnchorOf(rig, BodyRigAnchorSlot.Hand, i, kind);
        }

        return null;
    }
}
