using System.Linq;
using System.Numerics;
using Content.Shared._WG.BodyRig;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Random;

namespace Content.Client._WG.BodyRig;

// Parts that loop by themselves. The composites stop at the first of them, and what draws from there on are layers of
// their own, which take the loops' steps from the standing body's RSI whatever frame the rest is in. A frame that changes
// the part itself shows it as drawn there, and its loops wait until that is over. BodyRigSystem.Edge.cs has those that a frame
// carries over the edge of the canvas.
public sealed partial class BodyRigSystem
{
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>The time of a loop that has stopped. One that is about to play for the first time counts up to 0.</summary>
    private const float Stopped = float.NegativeInfinity;

    /// <summary>What a loop that shows nothing is at.</summary>
    private const float Resting = -1;

    private bool _loop;

    /// <summary>The layer at the top of a depth: its composite, or the last run of parts over it.</summary>
    /// <param name="depth"><see cref="BehindKey"/>, <see cref="BodyKey"/> or <see cref="FrontKey"/>.</param>
    public bool TryGetTop(Entity<SpriteComponent?> sprite, string depth, out int index)
    {
        if (!_sprite.LayerMapTryGet(sprite, depth, out index, false))
            return false;

        for (var i = 1; _sprite.LayerMapTryGet(sprite, SliceKey(depth, i), out var over, false); i++)
        {
            index = over;
        }

        return true;
    }

    /// <summary>The layer of a run of parts over a depth's composite, from 1.</summary>
    public static string SliceKey(string depth, int index)
    {
        return $"{depth}-{index}";
    }

    /// <summary>The step a looping part shows, 0 at rest; -1 for a body drawn without one.</summary>
    /// <param name="looped">Its place among <see cref="BodyRigBaked.Looped"/>.</param>
    public int StepOf(EntityUid uid, int looped)
    {
        return _worn.TryGetValue(uid, out var worn) && looped < worn.Steps.Length ? worn.Steps[looped] : -1;
    }

    /// <summary>
    /// Has another system change a layer of its own whenever a looping part shows another step or lies elsewhere, and
    /// now, until the layer is let go of (<see cref="ReleaseLayer"/>).
    /// </summary>
    public void FollowLoop(EntityUid uid, string key, int looped, Action<BodyRigStep> change)
    {
        if (!_worn.TryGetValue(uid, out var worn) || looped >= worn.Steps.Length)
            return;

        worn.LoopFollowers[key] = (looped, change);
        change(StepOf(worn, looped));
    }

    private static BodyRigStep StepOf(Worn worn, int looped)
    {
        if (worn.Posed is not { } posed)
            return new BodyRigStep(null, worn.Steps[looped], Vector2.Zero);

        if (posed.Changes[looped])
            return new BodyRigStep(posed, 0, Vector2.Zero);

        if (SticksOut(worn, looped))
            return new BodyRigStep(Within(worn, looped), 0, Vector2.Zero);

        var root = worn.Variant.Baked.Looped[looped].Root;
        return new BodyRigStep(null, worn.Steps[looped], ToOffset(posed.Moves[root][worn.Facing]));
    }

    private void AddSlices(Entity<SpriteComponent?> sprite, Worn worn)
    {
        foreach (var slice in worn.Variant.Baked.Slices)
        {
            var depth = slice.Depth switch
            {
                BodyRigDepth.Behind => BehindKey,
                BodyRigDepth.Body => BodyKey,
                _ => FrontKey,
            };
            if (!TryGetTop(sprite, depth, out var top))
                continue;

            var key = SliceKey(depth, slice.Index);
            var index = _sprite.AddRsiLayer(sprite, BodyRigVariant.SliceState(slice, 0), worn.Variant.Body, top + 1);
            _sprite.LayerMapSet(sprite, key, index);
            _sprite.LayerSetOffset(sprite, index, BodyOffset(worn.Variant.Rig));
            worn.Slices.Add((slice, key));
        }
    }

    /// <summary>Has the runs of parts show the frame the body is in and the steps its looping parts are.</summary>
    private void ShowSlices(Entity<SpriteComponent?> sprite, Worn worn)
    {
        var variant = worn.Variant;
        CutSteps(sprite.Owner, worn);
        foreach (var (slice, key) in worn.Slices)
        {
            var owner = slice.Owner[worn.Facing];
            var step = owner < 0 ? new BodyRigStep(worn.Posed, 0, Vector2.Zero) : StepOf(worn, owner);
            var nothing = step.Posed is { Body: null };
            if (_sprite.LayerMapTryGet(sprite, key, out var index, false) && sprite.Comp![index].Visible == nothing)
                _sprite.LayerSetVisible(sprite, index, !nothing);

            if (nothing)
                continue;

            SetArt(sprite, key, step.Posed?.Body ?? variant.Body, BodyRigVariant.SliceState(slice, step.Step));
            _sprite.LayerSetOffset(sprite, key, BodyOffset(variant.Rig) + step.Move);
        }
    }

    private void UpdateLoops(EntityUid uid, Worn worn, float frameTime)
    {
        if (worn.Steps.Length == 0)
            return;

        var changed = false;
        TryComp<BodyRigPosesComponent>(uid, out var poses);
        var plays = _animate && _loop && (!TryComp<MobStateComponent>(uid, out var mob) || mob.CurrentState == MobState.Alive);
        RunLoops(uid, worn, plays, poses, frameTime * 1000);
        for (var i = 0; i < worn.Steps.Length; i++)
        {
            var step = StepFor(worn, worn.Variant.Baked.Looped[i]);
            // A frame that changes the part shows it as it is drawn there.
            if (worn.Posed?.Changes[i] == true)
                step = 0;

            changed |= worn.Steps[i] != step;
            worn.Steps[i] = step;
        }

        if (!changed)
            return;

        var sprite = new Entity<SpriteComponent?>(uid, Comp<SpriteComponent>(uid));
        ShowSlices(sprite, worn);
        PlaceAll(sprite, worn);
    }

    /// <summary>The step a looping part should show: that of the loop that goes first of those that play.</summary>
    private static int StepFor(Worn worn, BodyRigLooped looped)
    {
        var found = 0;
        var rank = -1;
        foreach (var (loop, number, first) in looped.Loops)
        {
            var at = worn.Loops[number].At;
            // What the player plays goes before what moving or standing does, and that before what always plays.
            var order = loop.When switch
            {
                BodyRigWhen.Button => 2,
                BodyRigWhen.Always => 0,
                _ => 1,
            };
            if (at < 0 || order <= rank || loop.FrameAt(at) is not (>= 0 and var frame))
                continue;

            found = first + frame;
            rank = order;
        }

        return found;
    }

    /// <summary>
    /// Takes a body's loops some time on. Each keeps its own time or goes by that of the one it follows, which runs while either
    /// plays, so that what goes together stays together whichever of them shows.
    /// </summary>
    private void RunLoops(EntityUid uid, Worn worn, bool plays, BodyRigPosesComponent? poses, float time)
    {
        if (_shown.TryGetValue(uid, out var shown) && shown is { } doll && doll.Trigger == BodyRigTrigger.Loop)
        {
            for (var i = 0; i < worn.Loops.Length; i++)
            {
                RehearseLoop(worn.Loops[i], i == doll.Number, doll.Frame, time);
            }

            return;
        }

        bool? moves = null;
        for (var i = 0; i < worn.Loops.Length; i++)
        {
            worn.Loops[i].Plays = IsPlayed(uid, worn, worn.Loops[i].Loop.When, i, plays, poses, ref moves);
            worn.Loops[i].Runs = false;
        }

        foreach (var loop in worn.Loops)
        {
            if (loop.Plays)
                (Leader(worn, loop) ?? loop).Runs = true;
        }

        for (var i = 0; i < worn.Loops.Length; i++)
        {
            var loop = worn.Loops[i];
            if (!loop.Runs)
                loop.Time = Stopped;
            else if (loop.Loop.When == BodyRigWhen.Button && loop.Loop.LongestWait == 0)
                loop.Time = Math.Max(0, (float) (_timing.CurTime - BodyRigPoseSystem.PlayedSince(poses!, i)!.Value).TotalMilliseconds);
            else
                Advance(loop, time);
        }

        foreach (var loop in worn.Loops)
        {
            var leader = Leader(worn, loop);
            var at = (leader ?? loop).Time;
            var rests = (leader != null || loop.Loop.LongestWait > 0) && at >= loop.Length;
            loop.At = loop.Plays && at >= 0 && !rests ? at : Resting;
        }
    }

    /// <summary>The loop another one goes by the time of, or null for one that keeps its own.</summary>
    private static WornLoop? Leader(Worn worn, WornLoop loop)
    {
        return loop.Loop.Follows is >= 0 and var number && number < worn.Loops.Length && worn.Loops[number].Loop.When != BodyRigWhen.Button
            ? worn.Loops[number]
            : null;
    }

    /// <summary>Whether a loop is one that its wearer, or a doll, plays now.</summary>
    private bool IsPlayed(EntityUid uid, Worn worn, BodyRigWhen when, int number, bool plays, BodyRigPosesComponent? poses, ref bool? moves)
    {
        // On the way from one pose to another it neither stands nor walks.
        if (!worn.Flow.Arrived && when is BodyRigWhen.Standing or BodyRigWhen.Moving)
            return false;

        if (_walked.ContainsKey(uid))
            return when is BodyRigWhen.Always or BodyRigWhen.Moving;

        if (_shown.TryGetValue(uid, out var shown))
        {
            // A doll that plays something else does what its wearer would meanwhile.
            var meanwhile = shown?.Trigger == BodyRigTrigger.Walk ? BodyRigWhen.Moving : BodyRigWhen.Standing;
            return shown is { } doll && doll.Frame == null && (when == BodyRigWhen.Always || when == meanwhile);
        }

        if (!plays)
            return false;

        if (when == BodyRigWhen.Button)
            return poses != null && BodyRigPoseSystem.PlayedSince(poses, number) != null;

        if (when == BodyRigWhen.Always)
            return true;

        moves ??= IsMoving(uid, out _, out _);
        return moves == (when == BodyRigWhen.Moving);
    }

    /// <summary>Takes a loop that keeps its own time on. After each play of one that starts over comes another wait.</summary>
    private void Advance(WornLoop loop, float time)
    {
        var (shortest, longest) = (loop.Loop.ShortestWait, loop.Loop.LongestWait);
        if (loop.Time == Stopped)
        {
            // Within the longest, so that not all of a body's loops begin at once. One with a button answers it at once.
            loop.Time = loop.Loop.When == BodyRigWhen.Button ? 0 : -_random.NextFloat(0, longest);
            loop.Wait = _random.NextFloat(shortest, longest);
            return;
        }

        loop.Time += time;
        var over = loop.Time - loop.Length - loop.Wait;
        if (loop.Loop.Play != BodyRigPlay.Loop || over < 0)
            return;

        loop.Wait = _random.NextFloat(shortest, longest);
        loop.Time = over % Math.Max(1, loop.Length + loop.Wait);
    }

    /// <summary>Has a doll play one loop by itself, or show one of its frames.</summary>
    private static void RehearseLoop(WornLoop loop, bool shows, int? frame, float time)
    {
        loop.Plays = loop.Runs = shows;
        if (!shows)
            loop.Time = Stopped;
        else if (frame is { } only)
            loop.Time = loop.Loop.Frames.Take(only).Sum(before => before.Time);
        else if (loop.Time < 0)
            loop.Time = 0;
        else if (loop.Loop.Play == BodyRigPlay.Loop)
            loop.Time = (loop.Time + time) % Math.Max(1, loop.Length);
        else
            // One that ends is played again for the player to see.
            loop.Time = loop.Time + time > loop.Length + Pause ? 0 : loop.Time + time;

        loop.At = shows ? loop.Time : Resting;
    }

    /// <summary>A loop of a body that is worn, and where it is.</summary>
    private sealed class WornLoop
    {
        public readonly BodyRigAnimation Loop;

        /// <summary>How long all of its frames take, in milliseconds.</summary>
        public readonly int Length;

        /// <summary>How long ago its last play began, in milliseconds; less than 0 before the first, and <see cref="Stopped"/>.</summary>
        public float Time = Stopped;

        /// <summary>How long it waits after that play.</summary>
        public float Wait;

        /// <summary>Whether its wearer has it play now.</summary>
        public bool Plays;

        /// <summary>Whether its time goes on, for itself or for one that follows it.</summary>
        public bool Runs;

        /// <summary>The time whose frame it shows, or <see cref="Resting"/>.</summary>
        public float At = Resting;

        public WornLoop(BodyRigAnimation loop)
        {
            Loop = loop;
            Length = loop.Length;
        }
    }
}

/// <summary>How a looping part is drawn now.</summary>
/// <param name="Posed">The frame of an animation that changes it, or would carry some of it off the canvas, if one is shown: it is as it is there.</param>
/// <param name="Step">Otherwise the step of its loops, 0 at rest.</param>
/// <param name="Move">And how far the frame shown carries it.</param>
public readonly record struct BodyRigStep(BodyRigPosed? Posed, int Step, Vector2 Move);
