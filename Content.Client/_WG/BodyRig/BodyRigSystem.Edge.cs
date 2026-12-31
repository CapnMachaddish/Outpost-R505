using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._WG.BodyRig;

// Nothing of a body is drawn outside its canvas. A picture of it can't be, but layers of its own that a frame only carries
// along could: looping parts, and with them the wounds, markings and visor on them. Where that would put anything over the
// edge, they are shown as drawn anew in that frame, which cuts them. Of a loop's step that takes a picture, made a few at a
// time; until it is there, and past the most that are kept, the part shows at rest there. A step that is off the canvas
// altogether takes none, as a body may keep parts there that only some of its frames show.
public sealed partial class BodyRigSystem
{
    /// <summary>The most cut pictures kept for a body.</summary>
    private const int MaxCuts = 128;

    /// <summary>The most of them that are made each time the screen is drawn, for all bodies together.</summary>
    private const int MaxMadeCuts = 2;

    private int _madeCuts;

    private int _cutCount;

    /// <summary>The bodies that some are still to be made for, the one that waits longest first.</summary>
    private readonly List<EntityUid> _uncut = new();

    /// <summary>Whether the step a looping part shows sticks out of the canvas where the frame shown has it.</summary>
    private static bool SticksOut(Worn worn, int looped)
    {
        if (worn.Posed is not { } posed || posed.Changes[looped])
            return false;

        var variant = worn.Variant;
        var move = posed.Moves[variant.Baked.Looped[looped].Root][worn.Facing];
        return !BodyRigLoops.Fits(variant.Baked.Reach[looped][worn.Steps[looped]][worn.Facing], move, variant.Canvas);
    }

    /// <summary>Whether a looping part is off the canvas altogether where the frame shown has it, in some step.</summary>
    private static bool IsOff(Worn worn, int looped, int step)
    {
        var variant = worn.Variant;
        return BodyRigLoops.IsOff(variant.Baked.Reach[looped][step][worn.Facing],
            worn.Posed!.Moves[variant.Baked.Looped[looped].Root][worn.Facing], variant.Canvas);
    }

    /// <summary>What a looping part that sticks out is shown as: the frame's own art of it, a picture of its step cut there, or nothing.</summary>
    private static BodyRigPosed Within(Worn worn, int looped)
    {
        var step = worn.Steps[looped];
        if (IsOff(worn, looped, step))
            return IsOff(worn, looped, 0) ? worn.Posed! : NothingOf(worn.Variant, looped);

        return worn.Variant.Cuts.GetValueOrDefault((worn.Posed!, looped, step)) ?? worn.Posed!;
    }

    /// <summary>A looping part of which nothing shows, which has no picture.</summary>
    private static BodyRigPosed NothingOf(BodyRigVariant variant, int looped)
    {
        if (variant.Nothing.TryGetValue(looped, out var known))
            return known;

        var parts = variant.Baked.Looped[looped].Parts;
        var frame = new BodyRigFrame();
        var moves = new Vector2i[parts.Length][];
        for (var part = 0; part < parts.Length; part++)
        {
            moves[part] = new Vector2i[BodyRigRules.Facings];
            if (!parts[part])
                continue;

            Array.Fill(moves[part], new Vector2i(variant.Canvas, 0));
            frame.Parts.Add(new BodyRigFramePart { Part = part, Pixels = variant.Blank });
        }

        return variant.Nothing[looped] = new BodyRigPosed
        {
            Variant = variant,
            Trigger = BodyRigTrigger.Loop,
            Number = looped,
            Frame = frame,
            Moves = moves,
            Changes = variant.Baked.Looped.ConvertAll(_ => true),
        };
    }

    /// <summary>Makes the cut pictures of the steps shown that stick out.</summary>
    private void CutSteps(EntityUid uid, Worn worn)
    {
        for (var i = 0; i < worn.Steps.Length; i++)
        {
            // At rest it is in the frame's own picture, cut already.
            if (worn.Steps[i] == 0 || !SticksOut(worn, i) || IsOff(worn, i, worn.Steps[i]))
                continue;

            var cuts = worn.Variant.Cuts;
            var key = (worn.Posed!, i, worn.Steps[i]);
            if (cuts.ContainsKey(key) || cuts.Count >= MaxCuts || !MayMake(uid, ref _madeCuts, MaxMadeCuts, _uncut))
                continue;

            cuts[key] = null;
            try
            {
                cuts[key] = Cut(worn.Variant, worn.Posed!, i, worn.Steps[i]);
            }
            catch (Exception e)
            {
                Fail(worn.Variant.Key, "Cutting a looping part", e);
            }
        }
    }

    /// <summary>A step of a looping part in a frame of an animation, as a frame of its own that draws it anew.</summary>
    private BodyRigPosed? Cut(BodyRigVariant variant, BodyRigPosed posed, int looped, int step)
    {
        var loop = variant.Baked.Looped[looped];
        var rig = BodyRigPose.Apply(BodyRigPose.Apply(variant.Rig, loop.Frames[step - 1]), posed.Frame);
        var states = new List<BodyRigState>();
        foreach (var slice in variant.Baked.Slices)
        {
            if (Array.IndexOf(slice.Owner, looped) < 0)
                continue;

            var sheet = new byte[BodyRigRules.SheetBytes(variant.Canvas)];
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                if (slice.Owner[f] == looped)
                    BodyRigBaker.Composite(rig, slice.Parts[f], f, sheet);
            }

            states.Add(new BodyRigState(BodyRigVariant.SliceState(slice, 0), new[] { sheet }));
        }

        var frame = new BodyRigFrame();
        var moves = new Vector2i[posed.Moves.Length][];
        for (var part = 0; part < moves.Length; part++)
        {
            moves[part] = (Vector2i[]) posed.Moves[part].Clone();
            if (!loop.Parts[part])
                continue;

            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                moves[part][f] += loop.Moves[step - 1][part][f];
            }

            frame.Parts.Add(new BodyRigFramePart { Part = part, Pixels = rig.Parts[part].Pixels });
        }

        var name = $"cut{++_cutCount}";
        var cut = new BodyRigArt(variant.Canvas, states, true);
        if (LoadRsi(name, $"A cut part of custom body {variant.Key}", cut) is not { } art)
            return null;

        CountCloth(variant, null, cut.Bytes + frame.Parts.Count * (long) BodyRigRules.SheetBytes(variant.Canvas));
        return new BodyRigPosed
        {
            Variant = variant,
            Name = name,
            Trigger = posed.Trigger,
            Number = posed.Number,
            // Apart from every frame of the animation, for what others keep of it.
            Index = FirstCut + _cutCount,
            Frame = frame,
            Moves = moves,
            Changes = variant.Baked.Looped.ConvertAll(_ => true),
            Body = art,
        };
    }

    /// <summary>Past the index of any frame.</summary>
    private const int FirstCut = 1000;

    /// <summary>Shows a body anew whose cut pictures had to wait.</summary>
    private void ShowCuts(Entity<SpriteComponent?> sprite, Worn worn)
    {
        ShowSlices(sprite, worn);
        PlaceAll(sprite, worn);
    }
}
