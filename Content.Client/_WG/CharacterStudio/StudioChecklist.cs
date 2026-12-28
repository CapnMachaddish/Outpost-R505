using System.Linq;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.LimbTargeting;

namespace Content.Client._WG.CharacterStudio;

/// <summary>Something left to do on a body: what it is, and where in the studio it is done.</summary>
/// <param name="Loc">Its Fluent id, given the part's name as "part" and <paramref name="Number"/> as "number".</param>
/// <param name="Blocks">Whether the body can't be saved until it is done.</param>
/// <param name="Part">The part it is about, or -1 for the body.</param>
/// <param name="Mode">The mode it is done in; null for one that isn't done on the canvas.</param>
/// <param name="Facing">The facing it is about, or -1.</param>
/// <param name="Anchor">The anchor it is about.</param>
/// <param name="Text">What it says, for one that isn't about a part.</param>
public readonly record struct StudioTask(
    string Loc,
    bool Blocks,
    int Part = -1,
    int Number = 0,
    UI.StudioMode? Mode = null,
    int Facing = -1,
    BodyRigAnchorSlot? Anchor = null,
    string? Text = null);

/// <summary>Works out what is left to do on a body: what the server would refuse it for, and what is easily forgotten.</summary>
public static class StudioChecklist
{
    private const int South = 0;
    private const int North = 1;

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

        for (var i = 0; i < body.Parts.Count; i++)
        {
            AddHints(tasks, body, i);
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

    /// <summary>What was likely forgotten on one part. A species' own parts, as a new body has them, give none.</summary>
    private static void AddHints(List<StudioTask> tasks, BodyRigData body, int index)
    {
        var part = body.Parts[index];
        var drawn = Enumerable.Range(0, BodyRigRules.Facings).Where(f => StudioBody.Centre(body, index, f) != null).ToList();
        if (drawn.Count == 0)
        {
            tasks.Add(new StudioTask("wg-character-studio-task-empty", false, index, 0, UI.StudioMode.Draw));
            return;
        }

        // The body hides the far arm of a side view, so a limb is only missed from a side it is drawn on neither of.
        // Decoration is often on one side only.
        if (part.Kind != BodyRigKind.None)
        {
            if (part.Kind == BodyRigKind.Tail)
                drawn = Enumerable.Range(0, BodyRigRules.Facings).Where(f => TailDrawn(body, index, f)).ToList();

            foreach (var facing in new[] { South, North })
            {
                if (!drawn.Contains(facing))
                    tasks.Add(new StudioTask($"wg-character-studio-task-empty-{(facing == South ? "south" : "north")}", false, index, 0, UI.StudioMode.Draw, facing));
            }

            if (!drawn.Exists(f => f > North))
                tasks.Add(new StudioTask("wg-character-studio-task-empty-sides", false, index, 0, UI.StudioMode.Draw, North + 1));
        }

        if (part.Parent < 0 && part.Kind != BodyRigKind.Torso)
            tasks.Add(new StudioTask("wg-character-studio-task-loose", false, index));

        if (body.GetAnchor(BodyRigAnchorSlot.Hand, index) == null && BodyRigRules.Can(part, BodyRigAbility.Holds) && !IsHumanHand(body, index))
            tasks.Add(new StudioTask("wg-character-studio-task-hold", false, index, 0, UI.StudioMode.Anchors, -1, BodyRigAnchorSlot.Hand));

        if (part.Kind is BodyRigKind.None or BodyRigKind.Tail or BodyRigKind.Segment)
            return;

        var slots = Enumerable.Range(0, BodyRigRules.WarpedSlots.Length).Select(s => StudioBody.Dressing(body, index, s)).ToList();
        if (slots.TrueForAll(dressing => dressing == StudioDressing.Unreachable))
            tasks.Add(new StudioTask("wg-character-studio-task-unreachable", false, index, 0, UI.StudioMode.Clothing));
        else if (slots.TrueForAll(dressing => dressing is StudioDressing.Bare or StudioDressing.Uncovered or StudioDressing.Under))
            tasks.Add(new StudioTask("wg-character-studio-task-bare", false, index, 0, UI.StudioMode.Clothing));
    }

    /// <summary>
    /// Whether a tail or another layer of it has art in a facing. A species tail is often two parts, one behind the
    /// body and one in front: tails attached to the same part, or a decoration that kept the tail's name.
    /// </summary>
    private static bool TailDrawn(BodyRigData body, int index, int facing)
    {
        var tail = body.Parts[index];
        return Parts(body, other => other == tail
                                    || other.Kind == BodyRigKind.Tail && other.Parent == tail.Parent
                                    || other.Kind is BodyRigKind.Tail or BodyRigKind.None && other.Name == tail.Name)
            .Exists(part => StudioBody.Centre(body, part, facing) != null);
    }

    /// <summary>Whether items held by a part are where they should be without being placed: the first hand of its side.</summary>
    private static bool IsHumanHand(BodyRigData body, int index)
    {
        var part = body.Parts[index];
        return part.Kind == BodyRigKind.Hand && part.Side != BodyRigSide.Middle
               && body.Parts.FindIndex(p => p.Side == part.Side && BodyRigRules.Can(p, BodyRigAbility.Holds)) == index;
    }
}
