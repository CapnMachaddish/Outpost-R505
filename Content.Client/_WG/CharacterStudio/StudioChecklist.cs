using System.Linq;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.LimbTargeting;

namespace Content.Client._WG.CharacterStudio;

/// <summary>Something left to do on a body: what it is, and where in the studio it is done.</summary>
/// <param name="Loc">Its Fluent id, given the part's name as "part" and <paramref name="Number"/> as "number".</param>
/// <param name="Blocks">Whether nothing can be saved or worn until it is done. The rest are guesses.</param>
/// <param name="Part">The part it is about, or -1 for the body.</param>
/// <param name="Mode">The mode it is done in; null for one that isn't done on the canvas.</param>
/// <param name="Facing">The facing it is about, or -1.</param>
/// <param name="Anchor">The anchor it is about.</param>
/// <param name="Text">What it says, for one that isn't about a part.</param>
/// <param name="Marking">The key of the marking it is about.</param>
public readonly record struct StudioTask(
    string Loc,
    bool Blocks,
    int Part = -1,
    int Number = 0,
    UI.StudioMode? Mode = null,
    int Facing = -1,
    BodyRigAnchorSlot? Anchor = null,
    string? Text = null,
    int? Marking = null)
{
    /// <summary>Whether it is about the character rather than the body open.</summary>
    public bool OfCharacter => Marking != null || Mode == UI.StudioMode.Organs;
}

/// <summary>Works out what is left to do on a body: what the server would refuse it for, and what is easily forgotten.</summary>
public static class StudioChecklist
{
    private const int South = 0;
    private const int North = 1;

    /// <summary>How much of a limb the body has to cover for it to count as hidden.</summary>
    private const float HiddenShare = 0.9f;

    public static List<StudioTask> Of(BodyRigData body, BodyRigRules.Limits limits)
    {
        var tasks = new List<StudioTask>();
        AddFaults(tasks, body, limits);

        // Whatever is refused and not told apart above, such as a frame out of place.
        if (tasks.Count == 0 && BodyRigRules.Validate(StudioDocument.Copy(body), limits, out var fault) is { } error)
            tasks.Add(new StudioTask(error, true, fault));

        if (BodyRigRules.Count(body, BodyRigAbility.Moves) == 0)
            tasks.Add(new StudioTask("wg-character-studio-task-no-legs", false));

        if (BodyRigRules.Count(body, BodyRigAbility.Holds) == 0)
            tasks.Add(new StudioTask("wg-character-studio-task-no-hands", false));

        var art = new bool[body.Parts.Count][];
        for (var i = 0; i < art.Length; i++)
        {
            art[i] = new bool[BodyRigRules.Facings];
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                art[i][f] = IsDrawn(body, i, f);
            }
        }

        for (var i = 0; i < body.Parts.Count; i++)
        {
            AddHints(tasks, body, i, art);
        }

        return tasks;
    }

    /// <summary>Everything the body would be refused for, each a task of its own.</summary>
    private static void AddFaults(List<StudioTask> tasks, BodyRigData body, BodyRigRules.Limits limits)
    {
        if (BodyRigRules.Count(body, BodyRigKind.Torso) == 0)
            tasks.Add(new StudioTask("wg-character-studio-task-torso-none", true));

        // The last ones are over, as the rules have it.
        Over("wg-character-studio-task-torsos", Parts(body, p => p.Kind == BodyRigKind.Torso), 1);
        Over("wg-character-studio-task-heads", Parts(body, p => p.Kind == BodyRigKind.Head), 1);
        Over("wg-character-studio-task-segments", Parts(body, p => p.Kind == BodyRigKind.Segment), BodyRigRules.MaxSegments);
        // A hand that is a pocket too counts twice, as the rules have it.
        var holders = Parts(body, p => BodyRigRules.Can(p, BodyRigAbility.Holds));
        holders.AddRange(Parts(body, p => p.Mount == BodyRigRules.PocketMount));
        Over("wg-character-studio-task-holders", holders, limits.MaxHolders);
        Over("wg-character-studio-task-movers", Parts(body, p => BodyRigRules.Can(p, BodyRigAbility.Moves)), limits.MaxMovers);
        Over("wg-character-studio-task-mounts", Parts(body, p => p.Mount.Length > 0), Math.Min(limits.MaxMounts, BodyRigRules.MaxMountsCap));
        if (limits.Budget > 0 && BodyRigRules.Cost(body, limits.Costs) > limits.Budget)
            tasks.Add(new StudioTask("wg-body-rig-error-budget", true));

        tasks.AddRange(BodyRigRules.Misused(body).Select(part => new StudioTask("wg-character-studio-task-core", true, part)));
        tasks.AddRange(BodyRigRules.Crowded(body)
            .Select(part => new StudioTask("wg-character-studio-task-crowded", true, part, WGLimbTargeting.MaxLimb)));

        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (BodyRigRules.FramePixels(body, f) < limits.MinPixels)
                tasks.Add(new StudioTask("wg-character-studio-task-small", true, -1, limits.MinPixels, UI.StudioMode.Draw, f));
            else if (BodyRigRules.CorePixels(body, f) < BodyRigRules.CoreMinimum(limits.MinPixels))
                tasks.Add(new StudioTask("wg-character-studio-task-small-core", true, -1, BodyRigRules.CoreMinimum(limits.MinPixels), UI.StudioMode.Draw, f));
        }

        void Over(string loc, List<int> parts, int max)
        {
            foreach (var part in parts.Skip(max))
            {
                tasks.Add(new StudioTask(loc, true, part, max));
            }
        }
    }

    private static List<int> Parts(BodyRigData body, Predicate<BodyRigPart> which)
    {
        return Enumerable.Range(0, body.Parts.Count).Where(i => which(body.Parts[i])).ToList();
    }

    /// <summary>
    /// What was likely forgotten on one part. A species' own parts, as a new body has them, give none. Nor does what is often
    /// meant: a limb in two layers, a view in which the body hides the part, or a part that only carries others.
    /// </summary>
    private static void AddHints(List<StudioTask> tasks, BodyRigData body, int index, bool[][] art)
    {
        var part = body.Parts[index];
        var layers = Parts(body, _ => true).FindAll(other => IsLayer(body, index, other));
        var drawn = Enumerable.Range(0, BodyRigRules.Facings).Where(f => layers.Exists(layer => art[layer][f])).ToList();
        if (drawn.Count == 0)
        {
            if (!IsBlankByDesign(body, index, art))
                tasks.Add(new StudioTask("wg-character-studio-task-empty", false, index, 0, UI.StudioMode.Draw));
        }
        // The body hides the far arm of a side view, so a limb is only missed from a side it is drawn on neither of.
        // Decoration is often on one side only.
        else if (part.Kind != BodyRigKind.None)
        {
            foreach (var facing in new[] { South, North })
            {
                if (!drawn.Contains(facing) && !IsBehindBody(body, part.Kind, layers, facing))
                    tasks.Add(new StudioTask($"wg-character-studio-task-empty-{(facing == South ? "south" : "north")}", false, index, 0, UI.StudioMode.Draw, facing));
            }

            if (!drawn.Exists(f => f > North))
                tasks.Add(new StudioTask("wg-character-studio-task-empty-sides", false, index, 0, UI.StudioMode.Draw, North + 1));
        }

        // Decoration on nothing stays where it is, as a halo does.
        if (part.Parent < 0 && part.Kind is not (BodyRigKind.Torso or BodyRigKind.None))
            tasks.Add(new StudioTask("wg-character-studio-task-loose", false, index));

        if (BodyRigRules.Can(part, BodyRigAbility.Holds)
            && !layers.Exists(layer => body.GetAnchor(BodyRigAnchorSlot.Hand, layer) != null || IsHumanHand(body, layer)))
            tasks.Add(new StudioTask("wg-character-studio-task-hold", false, index, 0, UI.StudioMode.Anchors, -1, BodyRigAnchorSlot.Hand));

        // Only cloth that the part was to wear is missed. Limbs without a side start with none, and the rest only go bare by choice.
        if (part.Kind is not (BodyRigKind.None or BodyRigKind.Tail or BodyRigKind.Segment)
            && Enumerable.Range(0, BodyRigRules.WarpedSlots.Length).Any(slot => BodyRigRules.Covers(slot, part.Wears[slot]))
            && layers.TrueForAll(layer => Array.TrueForAll(body.Parts[layer].Depth, depth => depth != BodyRigDepth.Body)))
            tasks.Add(new StudioTask("wg-character-studio-task-unreachable", false, index, 0, UI.StudioMode.Clothing));
    }

    /// <summary>Whether a part draws anything in a facing.</summary>
    private static bool IsDrawn(BodyRigData body, int index, int facing)
    {
        for (var y = 0; y < body.Canvas; y++)
        {
            for (var x = 0; x < body.Canvas; x++)
            {
                if (BodyRigRules.Opaque(body.Parts[index], body.Canvas, facing, x, y))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether another part, or the part itself, is a layer of the same limb. A limb is often two parts, one behind the body
    /// and one in front: of one kind and side on the same part, or a decoration that kept the limb's name. Layers of a tail
    /// may hang from each other too, as an imported one's do.
    /// </summary>
    private static bool IsLayer(BodyRigData body, int index, int other)
    {
        if (index == other)
            return true;

        BodyRigPart part = body.Parts[index], layer = body.Parts[other];
        if (part.Kind == BodyRigKind.None && layer.Kind == BodyRigKind.None)
            return false;

        if (part.Name == layer.Name && (part.Kind == layer.Kind && part.Side == layer.Side || part.Kind == BodyRigKind.None || layer.Kind == BodyRigKind.None))
            return true;

        return part.Kind == layer.Kind && part.Kind switch
        {
            BodyRigKind.Tail => part.Parent == layer.Parent || part.Parent == other || layer.Parent == index,
            BodyRigKind.Torso or BodyRigKind.Head or BodyRigKind.Segment => false,
            _ => part.Side == layer.Side && part.Parent == layer.Parent,
        };
    }

    /// <summary>Whether a part has a use without art of its own: it carries parts that have some, or gear, or is only drawn in frames.</summary>
    private static bool IsBlankByDesign(BodyRigData body, int index, bool[][] art)
    {
        var part = body.Parts[index];
        return part.Kind is not (BodyRigKind.Torso or BodyRigKind.Head)
               && (part.Mount.Length > 0
                   || StudioBody.Subtree(body, index).Any(other => Array.IndexOf(art[other], true) >= 0)
                   || body.Animations.Exists(animation => animation.Frames.Exists(frame => frame.Get(index)?.Pixels != null)));
    }

    /// <summary>
    /// Whether a limb that isn't drawn from the front or from the back would be hidden there: the body covers nearly all of
    /// where it is as seen from the other side. A tail is in front of the body from behind, so it is never hidden there.
    /// </summary>
    private static bool IsBehindBody(BodyRigData body, BodyRigKind kind, List<int> layers, int facing)
    {
        if (kind is BodyRigKind.Torso or BodyRigKind.Head || kind == BodyRigKind.Tail && facing == North)
            return false;

        var others = Parts(body, _ => true).FindAll(other => !layers.Contains(other));
        int seen = 0, covered = 0;
        for (var y = 0; y < body.Canvas; y++)
        {
            for (var x = 0; x < body.Canvas; x++)
            {
                if (!layers.Exists(layer => BodyRigRules.Opaque(body.Parts[layer], body.Canvas, South + North - facing, x, y)))
                    continue;

                seen++;
                // Turned about the middle of a human's square.
                var across = 2 * body.FrameX + BodyRigRules.FrameSize - 1 - x;
                if (across >= 0 && across < body.Canvas
                    && others.Exists(other => BodyRigRules.Opaque(body.Parts[other], body.Canvas, facing, across, y)))
                    covered++;
            }
        }

        return seen > 0 && covered >= seen * HiddenShare;
    }

    /// <summary>Whether items held by a part are where they should be without being placed: the first hand of its side.</summary>
    private static bool IsHumanHand(BodyRigData body, int index)
    {
        var part = body.Parts[index];
        return part.Kind == BodyRigKind.Hand && part.Side != BodyRigSide.Middle
               && body.Parts.FindIndex(p => p.Side == part.Side && BodyRigRules.Can(p, BodyRigAbility.Holds)) == index;
    }
}
