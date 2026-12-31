using System.Linq;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;

namespace Content.Client._WG.CharacterStudio;

// The frames of a body's animations. A part moves with what it is attached to, so a frame only lists what a part does
// besides that; whatever changes the parts keeps the frames right.
public static partial class StudioBody
{
    /// <summary>
    /// Adds a frame after another as a copy of it, or one at the end as the body stands, or as its pose ends for a pose's
    /// walk. Returns its index.
    /// </summary>
    /// <param name="after">The frame copied, or -1 for none.</param>
    public static int AddFrame(BodyRigData body, BodyRigTrigger trigger, int after, int number = 0)
    {
        var frames = body.Frames(trigger, number);
        var walks = trigger == BodyRigTrigger.Walk;
        var pose = walks ? BodyRigData.PoseOf(number) : -1;
        if (frames == null)
        {
            frames = new List<BodyRigFrame>();
            body.Animations.Add(new BodyRigAnimation { Trigger = trigger, Pose = pose, Gait = walks ? BodyRigData.GaitOf(number) : BodyRigGait.Walk, Frames = frames });
        }

        var at = after >= 0 ? after + 1 : frames.Count;
        var added = (after >= 0 ? frames[after] : LastFrame(body, pose))?.Clone() ?? new BodyRigFrame();
        // How long the pose's own frame shows says nothing about a step.
        if (after < 0)
            added.Time = BodyRigFrame.DefaultTime;

        frames.Insert(at, added);
        return at;
    }

    /// <summary>The last frame of a pose, which those of its walk start as; null for no pose.</summary>
    public static BodyRigFrame? LastFrame(BodyRigData body, int pose)
    {
        return pose >= 0 ? body.Frames(BodyRigTrigger.Pose, pose)?.LastOrDefault() : null;
    }

    /// <summary>Takes the walk and the run of a pose away.</summary>
    /// <param name="gait">The only one of the two to go.</param>
    public static void RemoveWalk(BodyRigData body, int pose, BodyRigGait? gait = null)
    {
        body.RemoveAnimations(animation => animation.Trigger == BodyRigTrigger.Walk && animation.Pose == pose && (gait == null || animation.Gait == gait));
    }

    /// <summary>Whether a pose can be struck from another: one that is held and isn't struck from it in turn.</summary>
    /// <param name="from">That other, or -1 for the standing body.</param>
    public static bool CanStartFrom(BodyRigData body, int pose, int from)
    {
        return from == -1
               || body.Animation(BodyRigTrigger.Pose, from) is { } before
               && before.Play != BodyRigPlay.Once
               && !BodyRigFlow.Chain(body.Nodes(), from).Contains(pose);
    }

    /// <summary>Sets what a pose does after its last frame. Nothing can be struck from one that ends, so what was is struck from where that is.</summary>
    public static void SetPlay(BodyRigData body, int pose, BodyRigPlay play)
    {
        var changed = body.Animation(BodyRigTrigger.Pose, pose)!;
        changed.Play = play;
        foreach (var other in body.Animations)
        {
            if (play == BodyRigPlay.Once && other.Trigger == BodyRigTrigger.Pose && other.From == pose)
                other.From = changed.From;
        }
    }

    /// <summary>Adds a pose of one frame, as the body stands, after the others. Returns its place among them.</summary>
    /// <param name="name">Names a pose by its number, from 1; tried until one is free.</param>
    public static int AddPose(BodyRigData body, Func<int, string> name)
    {
        var count = body.Count(BodyRigTrigger.Pose);
        var number = count + 1;
        while (body.Animations.Exists(pose => string.Equals(pose.Name, name(number), StringComparison.OrdinalIgnoreCase)))
        {
            number++;
        }

        var pose = new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = name(number) };
        pose.Frames.Add(new BodyRigFrame());
        body.Animations.Add(pose);
        return count;
    }

    /// <summary>Adds a loop of one frame, as the body stands, to a part after the others. Returns its place among them.</summary>
    public static int AddLoop(BodyRigData body, int part, string name)
    {
        var count = body.Count(BodyRigTrigger.Loop);
        var loop = new BodyRigAnimation { Trigger = BodyRigTrigger.Loop, Part = part, Name = FreeName(body, name) };
        loop.Frames.Add(new BodyRigFrame());
        body.Animations.Add(loop);
        return count;
    }

    /// <summary>A name with a number after it if a pose or a loop has it already.</summary>
    private static string FreeName(BodyRigData body, string name)
    {
        name = BodyRigRules.CleanName(name);
        var free = name;
        for (var number = 2; body.Animations.Exists(other => string.Equals(other.Name, free, StringComparison.OrdinalIgnoreCase)); number++)
        {
            var tail = $" {number}";
            free = name[..Math.Min(name.Length, BodyRigRules.MaxNameLength - tail.Length)].TrimEnd() + tail;
        }

        return free;
    }

    /// <summary>Whether a body has room for a loop of some frames.</summary>
    private static bool HasRoom(BodyRigData body, int frames, BodyRigCaps caps)
    {
        return body.Count(BodyRigTrigger.Loop) < caps.Loops
               && BodyRigRules.CountFrames(body, true) + frames <= caps.LoopFrames;
    }

    /// <summary>Takes a frame away, and the animation with its last one; with a pose goes its walk.</summary>
    public static void RemoveFrame(BodyRigData body, BodyRigTrigger trigger, int index, int number = 0)
    {
        body.Frames(trigger, number)!.RemoveAt(index);
        body.RemoveAnimations(animation => animation.Frames.Count == 0);
    }

    /// <summary>Moves a part in a frame, with all attached to it or without.</summary>
    public static void Pose(BodyRigData body, BodyRigFrame frame, int index, Vector2i[] by, bool attached)
    {
        var changed = frame.Ensure(index);
        var moves = new Vector2i[BodyRigRules.Facings];
        for (var f = 0; f < moves.Length; f++)
        {
            var to = new Vector2i(
                Math.Clamp(changed.X[f] + by[f].X, -body.Canvas, body.Canvas),
                Math.Clamp(changed.Y[f] + by[f].Y, -body.Canvas, body.Canvas));
            moves[f] = to - new Vector2i(changed.X[f], changed.Y[f]);
            (changed.X[f], changed.Y[f]) = (to.X, to.Y);
        }

        foreach (var part in attached ? Subtree(body, index) : new List<int> { index })
        {
            if (frame.Get(part) is { Pixels: { } drawn } redrawn)
                redrawn.Pixels = BodyRigPose.Shift(drawn, body.Canvas, moves);
        }

        // Parts move with what they are attached to, so the ones that stay have to move back.
        for (var i = 0; i < body.Parts.Count && !attached; i++)
        {
            if (body.Parts[i].Parent != index)
                continue;

            var child = frame.Ensure(i);
            for (var f = 0; f < moves.Length; f++)
            {
                child.X[f] = Math.Clamp(child.X[f] - moves[f].X, -body.Canvas, body.Canvas);
                child.Y[f] = Math.Clamp(child.Y[f] - moves[f].Y, -body.Canvas, body.Canvas);
            }
        }

        frame.Parts.RemoveAll(part => part.IsEmpty);
    }

    /// <summary>Takes a part back to how it stands in a frame. What is attached to it goes back with it.</summary>
    public static void ResetPart(BodyRigData body, BodyRigFrame frame, int index)
    {
        if (frame.Get(index) is not { } changed)
            return;

        var back = new Vector2i[BodyRigRules.Facings];
        for (var f = 0; f < back.Length; f++)
        {
            back[f] = new Vector2i(-changed.X[f], -changed.Y[f]);
        }

        changed.Pixels = null;
        changed.Cloth = null;
        Array.Clear(changed.Turn);
        Pose(body, frame, index, back, true);
    }

    /// <summary>Moves what was drawn anew of a part along with the art it stands in.</summary>
    public static void MoveRedrawn(BodyRigData body, int index, Vector2i[] by)
    {
        foreach (var frame in Frames(body))
        {
            if (frame.Get(index) is { Pixels: { } drawn } changed)
                changed.Pixels = BodyRigPose.Shift(drawn, body.Canvas, by);
        }
    }

    /// <summary>
    /// Gives a part the art it had in an earlier state of the same body with its opacity scaled: standing, and in each
    /// frame that draws it anew. Frames are matched by place, so nothing else may differ.
    /// </summary>
    public static void Fade(BodyRigData body, BodyRigData before, int part, float scale)
    {
        byte[] Faded(byte[] sheet) => scale == 1f ? sheet : CustomMarkingArt.FadeAlpha(sheet, scale);

        body.Parts[part].Pixels = Faded(before.Parts[part].Pixels);
        for (var a = 0; a < body.Animations.Count; a++)
        {
            for (var f = 0; f < body.Animations[a].Frames.Count; f++)
            {
                if (body.Animations[a].Frames[f].Get(part) is { Pixels: not null } drawn)
                    drawn.Pixels = Faded(before.Animations[a].Frames[f].Get(part)!.Pixels!);
            }
        }
    }

    /// <summary>The opacity of a part's most opaque pixel, standing or in a frame that draws it anew.</summary>
    public static byte Opacity(BodyRigData body, int part)
    {
        var most = CustomMarkingArt.MaxAlpha(body.Parts[part].Pixels);
        foreach (var frame in Frames(body))
        {
            if (frame.Get(part) is { Pixels: { } drawn })
                most = Math.Max(most, CustomMarkingArt.MaxAlpha(drawn));
        }

        return most;
    }

    /// <summary>Drops what loops do to parts that are no longer on the one they play on, and waits that don't apply, as saving would.</summary>
    public static void PruneLoops(BodyRigData body)
    {
        BodyRigLoops.TidyTiming(body);
        foreach (var loop in body.Animations)
        {
            if (loop.Trigger != BodyRigTrigger.Loop || loop.Part < 0 || loop.Part >= body.Parts.Count)
                continue;

            var under = Subtree(body, loop.Part);
            foreach (var frame in loop.Frames)
            {
                frame.Parts.RemoveAll(part => !under.Contains(part.Part));
                frame.Anchors.RemoveAll(anchor => !BodyRigLoops.Carries(body, loop, anchor.Slot, anchor.Part));
            }
        }
    }

    private static IEnumerable<BodyRigFrame> Frames(BodyRigData body)
    {
        return body.Animations.SelectMany(animation => animation.Frames);
    }

    /// <summary>Gives parts taken from a body what its frames do to them.</summary>
    private static void ExtractFrames(BodyRigData body, BodyRigData loose, List<int> parts)
    {
        var loops = body.Animations.FindAll(animation => animation.Trigger == BodyRigTrigger.Loop);
        // A loop goes where its part goes.
        var taken = loops.FindAll(loop => parts.Contains(loop.Part));
        foreach (var animation in body.Animations)
        {
            if (animation.Trigger == BodyRigTrigger.Loop && !taken.Contains(animation))
                continue;

            var copy = animation.Clone();
            copy.Part = parts.IndexOf(animation.Part);
            // One that stays behind is followed no more.
            if (copy.Follows >= 0)
                copy.Follows = copy.Follows < loops.Count ? taken.IndexOf(loops[copy.Follows]) : -1;

            foreach (var frame in copy.Frames)
            {
                frame.Parts.RemoveAll(part => !parts.Contains(part.Part));
                foreach (var part in frame.Parts)
                {
                    part.Part = parts.IndexOf(part.Part);
                }

                frame.Anchors.RemoveAll(anchor => !BodyRigRules.IsPartAnchor(anchor.Slot) || !parts.Contains(anchor.Part));
                foreach (var anchor in frame.Anchors)
                {
                    anchor.Part = parts.IndexOf(anchor.Part);
                    anchor.Renumber(parts.IndexOf);
                }
            }

            loose.Animations.Add(copy);
        }
    }

    /// <summary>
    /// Adds what another body's frames do to the parts added from it, where both have the same animation, and the loops
    /// of those parts while there is room.
    /// </summary>
    private static void GraftFrames(BodyRigData body, BodyRigData loose, int first, BodyRigCaps caps, List<int>? leaders)
    {
        var numbers = new Dictionary<BodyRigTrigger, int>();
        var loops = new List<(BodyRigAnimation? Copy, int Number, int Follows)>();
        foreach (var animation in loose.Animations)
        {
            if (animation.Trigger == BodyRigTrigger.Loop)
            {
                var place = body.Count(BodyRigTrigger.Loop);
                var copy = HasRoom(body, animation.Frames.Count, caps) ? GraftLoop(body, loose, animation, first) : null;
                loops.Add((copy, copy != null ? place : -1, animation.Follows));
                continue;
            }

            var number = numbers.GetValueOrDefault(animation.Trigger);
            numbers[animation.Trigger] = number + 1;
            if (animation.Trigger == BodyRigTrigger.Walk)
            {
                // A pose's walk is the same one only if the pose is.
                number = BodyRigData.WalkOf(animation.Pose, animation.Gait);
                if (animation.Pose >= 0
                    && body.Animation(BodyRigTrigger.Pose, animation.Pose)?.Name != loose.Animation(BodyRigTrigger.Pose, animation.Pose)?.Name)
                {
                    continue;
                }
            }

            if (body.Animation(animation.Trigger, number) is not { } known || known.Name != animation.Name || known.Frames.Count != animation.Frames.Count)
                continue;

            for (var i = 0; i < known.Frames.Count; i++)
            {
                GraftFrame(body, loose, animation.Frames[i], known.Frames[i], first);
            }
        }

        // Once all are there, as one may follow another after it.
        for (var i = 0; i < loops.Count; i++)
        {
            if (loops[i].Copy is not { } copy)
                continue;

            if (loops[i].Follows is >= 0 and var follows && follows < loops.Count)
                copy.Follows = loops[follows].Number;

            if (copy.Follows < 0 && leaders != null && i < leaders.Count)
                copy.Follows = leaders[i];
        }
    }

    private static BodyRigAnimation GraftLoop(BodyRigData body, BodyRigData loose, BodyRigAnimation loop, int first)
    {
        var copy = new BodyRigAnimation
        {
            Trigger = loop.Trigger,
            Name = FreeName(body, loop.Name),
            Play = loop.Play,
            When = loop.When,
            ShortestWait = loop.ShortestWait,
            LongestWait = loop.LongestWait,
            Part = loop.Part + first,
        };
        foreach (var frame in loop.Frames)
        {
            var grafted = new BodyRigFrame { Time = frame.Time };
            GraftFrame(body, loose, frame, grafted, first);
            copy.Frames.Add(grafted);
        }

        body.Animations.Add(copy);
        return copy;
    }

    private static void GraftFrame(BodyRigData body, BodyRigData loose, BodyRigFrame from, BodyRigFrame to, int first)
    {
        foreach (var part in from.Parts)
        {
            part.Part += first;
            // What was made on a larger canvas may move further than this one is wide.
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                part.X[f] = Math.Clamp(part.X[f], -body.Canvas, body.Canvas);
                part.Y[f] = Math.Clamp(part.Y[f], -body.Canvas, body.Canvas);
            }

            if (part.Pixels != null)
                part.Pixels = Shift(part.Pixels, loose.Canvas, body.Canvas, body.FrameX - loose.FrameX, body.FrameY - loose.FrameY);

            MovePivots(part, body.FrameX - loose.FrameX, body.FrameY - loose.FrameY, body.Canvas);

            to.Parts.Add(part);
        }

        foreach (var anchor in from.Anchors)
        {
            if (!BodyRigRules.IsPartAnchor(anchor.Slot))
                continue;

            anchor.Part += first;
            Regraft(body, loose, anchor, first);
            to.Anchors.Add(anchor);
        }
    }

    /// <summary>Flips what the frames do to a twin, as its art and anchors are flipped.</summary>
    private static void MirrorFrames(BodyRigData body, int twin)
    {
        foreach (var frame in Frames(body))
        {
            foreach (var anchor in frame.Anchors)
            {
                if (anchor.Part == twin)
                    Mirror(body, anchor);
            }

            if (frame.Get(twin) is not { } changed)
                continue;

            changed.Mirror(Axis(body));
            // The frame may lie anywhere on the canvas.
            MovePivots(changed, 0, 0, body.Canvas);
            if (changed.Pixels != null)
                changed.Pixels = MirrorPixels(changed.Pixels, body);
        }
    }

    /// <summary>Drops a part about to be taken away from every frame; what hangs from it keeps the move it made.</summary>
    private static void RemoveFromFrames(BodyRigData body, int index)
    {
        body.RemoveAnimations(animation => animation.Part == index);
        foreach (var animation in body.Animations)
        {
            if (animation.Part > index)
                animation.Part--;
        }

        foreach (var frame in Frames(body))
        {
            if (frame.Get(index) is { } gone)
            {
                frame.Parts.Remove(gone);
                for (var i = 0; i < body.Parts.Count; i++)
                {
                    if (body.Parts[i].Parent != index)
                        continue;

                    var child = frame.Ensure(i);
                    for (var f = 0; f < BodyRigRules.Facings; f++)
                    {
                        child.X[f] = Math.Clamp(child.X[f] + gone.X[f], -body.Canvas, body.Canvas);
                        child.Y[f] = Math.Clamp(child.Y[f] + gone.Y[f], -body.Canvas, body.Canvas);
                        if (child.Turn[f] == 0)
                            (child.Turn[f], child.PivotX[f], child.PivotY[f]) = (gone.Turn[f], gone.PivotX[f], gone.PivotY[f]);
                    }
                }
            }

            frame.Parts.RemoveAll(part => part.IsEmpty);
            foreach (var part in frame.Parts)
            {
                if (part.Part > index)
                    part.Part--;
            }

            frame.Anchors.RemoveAll(anchor => anchor.Part == index);
            foreach (var anchor in frame.Anchors)
            {
                if (anchor.Part > index)
                    anchor.Part--;

                anchor.Renumber(part => part == index ? -1 : part > index ? part - 1 : part);
            }
        }
    }

    private static void ReorderFrames(BodyRigData body, List<int> order)
    {
        foreach (var animation in body.Animations)
        {
            animation.Part = order.IndexOf(animation.Part);
        }

        foreach (var frame in Frames(body))
        {
            foreach (var part in frame.Parts)
            {
                part.Part = order.IndexOf(part.Part);
            }

            foreach (var anchor in frame.Anchors)
            {
                anchor.Part = order.IndexOf(anchor.Part);
                anchor.Renumber(order.IndexOf);
            }
        }
    }

    /// <summary>Moves what a frame turns the things on a part about, staying on a canvas.</summary>
    private static void MovePivots(BodyRigFramePart part, int dx, int dy, int canvas)
    {
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (part.Turn[f] == 0)
                continue;

            part.PivotX[f] = Math.Clamp(part.PivotX[f] + dx, 0, canvas);
            part.PivotY[f] = Math.Clamp(part.PivotY[f] + dy, 0, canvas);
        }
    }

    /// <summary>Has a frame turn what is on a part in a facing. The first turn is about the middle of the part's art.</summary>
    public static void TurnCarried(BodyRigData body, BodyRigFrame frame, int index, int facing, int degrees)
    {
        var changed = frame.Ensure(index);
        if (changed.Turn[facing] == 0)
        {
            var middle = Centre(body, index, facing) ?? BodyRigFit.Middle(body);
            (changed.PivotX[facing], changed.PivotY[facing]) = ((int) MathF.Round(middle.X), (int) MathF.Round(middle.Y));
        }

        changed.Turn[facing] = BodyRigAnchor.CleanTurn(degrees);
        if (changed.Turn[facing] == 0)
            changed.PivotX[facing] = changed.PivotY[facing] = 0;

        frame.Parts.RemoveAll(part => part.IsEmpty);
    }

    /// <summary>Takes the frames along to a canvas of another size.</summary>
    private static void ResizeFrames(BodyRigData body, int canvas, int dx, int dy)
    {
        foreach (var frame in Frames(body))
        {
            foreach (var part in frame.Parts)
            {
                if (part.Pixels != null)
                    part.Pixels = Shift(part.Pixels, body.Canvas, canvas, dx, dy);

                for (var f = 0; f < BodyRigRules.Facings; f++)
                {
                    part.X[f] = Math.Clamp(part.X[f], -canvas, canvas);
                    part.Y[f] = Math.Clamp(part.Y[f], -canvas, canvas);
                }

                MovePivots(part, dx, dy, canvas);
            }

            foreach (var anchor in frame.Anchors)
            {
                MoveBoxes(anchor, dx, dy, canvas);
                anchor.Clamp(canvas);
            }
        }
    }
}
