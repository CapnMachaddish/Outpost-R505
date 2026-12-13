using System.Numerics;
using Content.Shared._WG.BodyRig;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Client.GameObjects;

namespace Content.Client._WG.BodyRig;

// Parts that loop by themselves. The composites stop at the first of them, and what draws from there on are layers of
// their own, which take the loops' steps from the standing body's RSI whatever frame the rest is in. A frame that changes
// the part itself shows it as drawn there, and its loops wait until that is over.
public sealed partial class BodyRigSystem
{
    /// <summary>The time of a loop that doesn't play.</summary>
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
        foreach (var (slice, key) in worn.Slices)
        {
            var owner = slice.Owner[worn.Facing];
            var step = owner < 0 ? new BodyRigStep(worn.Posed, 0, Vector2.Zero) : StepOf(worn, owner);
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
        bool? moves = null;
        for (var i = 0; i < worn.Steps.Length; i++)
        {
            var step = StepFor(uid, worn, worn.Variant.Baked.Looped[i], plays, poses, ref moves, frameTime * 1000);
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
    private int StepFor(EntityUid uid, Worn worn, BodyRigLooped looped, bool plays, BodyRigPosesComponent? poses, ref bool? moves, float time)
    {
        var found = 0;
        var rank = -1;
        foreach (var (loop, number, first) in looped.Loops)
        {
            var at = PlayedFor(uid, worn, loop, number, plays, poses, ref moves, time);
            worn.LoopTimes[number] = at;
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

    /// <summary>How long a loop has played after some more time, in milliseconds, or <see cref="Resting"/>.</summary>
    private float PlayedFor(
        EntityUid uid,
        Worn worn,
        BodyRigAnimation loop,
        int number,
        bool plays,
        BodyRigPosesComponent? poses,
        ref bool? moves,
        float time)
    {
        var played = worn.LoopTimes[number];
        var next = played < 0 ? 0 : played + time;
        if (loop.Play == BodyRigPlay.Loop)
            next %= Math.Max(1, loop.Length);
        if (_shown.TryGetValue(uid, out var shown))
        {
            if (shown is not { } doll)
                return Resting;

            // A doll that plays something else does what its wearer would meanwhile.
            if (doll.Trigger != BodyRigTrigger.Loop)
            {
                var meanwhile = doll.Trigger == BodyRigTrigger.Walk ? BodyRigWhen.Moving : BodyRigWhen.Standing;
                return doll.Frame == null && (loop.When == BodyRigWhen.Always || loop.When == meanwhile) ? next : Resting;
            }

            if (doll.Number != number)
                return Resting;

            if (doll.Frame is { } only)
            {
                var before = 0;
                for (var i = 0; i < only && i < loop.Frames.Count; i++)
                {
                    before += loop.Frames[i].Time;
                }

                return before;
            }

            // A loop that ends is played again for the player to see.
            return loop.Play != BodyRigPlay.Loop && next > loop.Length + Pause ? 0 : next;
        }

        if (!plays)
            return Resting;

        if (loop.When == BodyRigWhen.Button)
        {
            return poses != null && BodyRigPoseSystem.PlayedSince(poses, number) is { } start
                ? Math.Max(0, (float) (_timing.CurTime - start).TotalMilliseconds)
                : Resting;
        }

        if (loop.When == BodyRigWhen.Always)
            return next;

        moves ??= IsMoving(uid, out _);
        return moves == (loop.When == BodyRigWhen.Moving) ? next : Resting;
    }
}

/// <summary>How a looping part is drawn now.</summary>
/// <param name="Posed">The frame of an animation that changes it, if one is shown: it is as it is there.</param>
/// <param name="Step">Otherwise the step of its loops, 0 at rest.</param>
/// <param name="Move">And how far the frame shown carries it.</param>
public readonly record struct BodyRigStep(BodyRigPosed? Posed, int Step, Vector2 Move);
