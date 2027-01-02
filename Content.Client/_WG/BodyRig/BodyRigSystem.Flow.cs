using System.Numerics;
using Content.Shared._WG.BodyRig;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._WG.BodyRig;

// Which frame a body shows. The server says which pose it goes to; the way there is walked here from where the body is drawn, so
// that it never jumps, whatever the clocks say and however late the word or a frame's art comes. Only a body that wasn't seen
// before is put where the server has it. Walks go by the ground covered if they have a stride.
public sealed partial class BodyRigSystem
{
    /// <summary>From this many tiles a second a body runs.</summary>
    private const float RunFrom = 3.4f;

    /// <summary>And below this many it walks. In between it goes on as it did.</summary>
    private const float WalkBelow = 3f;

    /// <summary>How long a change of speed takes to be noticed, in seconds: one that sets out is slow for a moment.</summary>
    private const float SpeedTime = 0.25f;

    /// <summary>The most that one drawing of the screen counts for in that, so that a hitch is no change of speed.</summary>
    private const float MostPart = 0.1f;

    /// <summary>From this much of the time against the way it faces a body goes backwards.</summary>
    private const float MostlyBack = 0.7f;

    /// <summary>Faster than this, in tiles a second, nothing walks: it was moved.</summary>
    private const float MostSpeed = 20;

    /// <summary>What a body may be put right by on top of that, in tiles.</summary>
    private const float MostSlip = 0.25f;

    /// <summary>The most of a way that is gone each time the screen is drawn, in milliseconds, so that a hitch skips little of it.</summary>
    private const float MostGone = 100;

    /// <summary>How long a way waits for the art of a frame, in seconds. After that it goes on without.</summary>
    private const float MostLate = 1;

    /// <summary>How long after a body got to a pose it is only put there, in milliseconds: it wasn't seen meanwhile.</summary>
    private const double MostBehind = 1000;

    /// <summary>How fast the ground goes under a doll that walks or runs, in tiles a second.</summary>
    private static float DollSpeed(BodyRigGait gait)
    {
        return gait == BodyRigGait.Run ? MovementSpeedModifierComponent.DefaultBaseSprintSpeed : MovementSpeedModifierComponent.DefaultBaseWalkSpeed;
    }

    /// <summary>The frame a body should show now, or null for standing.</summary>
    private BodyRigPosed? Wanted(EntityUid uid, Worn worn, float frameTime)
    {
        var flow = worn.Flow;
        var covered = Cover(uid, flow, frameTime);
        if (_shown.TryGetValue(uid, out var shown))
            return shown is { } doll ? Act(worn, doll.Trigger, doll.Number, doll.Frame, frameTime) : null;

        if (_animate && TryComp<BodyRigPosesComponent>(uid, out var poses))
            Follow(flow, poses);
        else
            flow.Stand();

        if (!Go(worn, frameTime, out var shows))
        {
            flow.Rest();
            return shows;
        }

        var pose = flow.At.Pose;
        if (_animate && IsMoving(uid, out var pace, out var speed))
            return Walk(uid, worn, covered, speed, pace, frameTime);

        flow.Walks = false;
        if (pose < 0 && _animate && IsTalking(uid) && worn.Variant.Rig.Animation(BodyRigTrigger.Talk) != null)
            return Cycle(worn, BodyRigTrigger.Talk, 0, 0, frameTime);

        flow.Rest();
        return Here(worn, FrameOf(worn.Variant, flow.At));
    }

    /// <summary>The frame of a body that goes somewhere, standing or in the pose it is in.</summary>
    /// <param name="covered">The tiles it went since the last one; less than 0 for backwards.</param>
    /// <param name="speed">How fast it means to go, in tiles a second.</param>
    /// <param name="pace">How fast that plays what goes by time.</param>
    private BodyRigPosed? Walk(EntityUid uid, Worn worn, float covered, float speed, float pace, float frameTime)
    {
        var flow = worn.Flow;
        covered = Hasten(flow, covered, speed, frameTime);
        if (worn.Variant.Rig.WalkFor(flow.At.Pose, flow.Runs ? BodyRigGait.Run : BodyRigGait.Walk) is { } walk)
            return Cycle(worn, BodyRigTrigger.Walk, walk, covered / Math.Max(0.1f, Comp<SpriteComponent>(uid).Scale.X), frameTime * (flow.Backwards ? -pace : pace));

        return flow.At.Pose >= 0 ? Here(worn, FrameOf(worn.Variant, flow.At)) : null;
    }

    /// <summary>Takes note of where the server has a body go.</summary>
    private void Follow(Flow flow, BodyRigPosesComponent poses)
    {
        var led = (poses.Start, poses.Pose, poses.Hurries, poses.AtOnce);
        if (flow.Led == led)
            return;

        var gone = (_timing.CurTime - poses.Start).TotalMilliseconds;
        if (flow.Led is not { } before || poses.AtOnce || gone > BodyRigPoseSystem.WayOf(poses).Length + MostBehind)
            flow.Set(BodyRigPoseSystem.WayOf(poses), poses.Hurries, gone);
        else if ((before.Pose, before.Hurries) != (poses.Pose, poses.Hurries))
            flow.Set(BodyRigFlow.To(BodyRigPoseSystem.NodesOf(poses), flow.At, poses.Pose, poses.Hurries), poses.Hurries);

        flow.Led = led;
    }

    /// <summary>Takes a body on along its way. False until it is there, with the frame it shows meanwhile.</summary>
    private bool Go(Worn worn, float frameTime, out BodyRigPosed? shows)
    {
        var flow = worn.Flow;
        shows = null;
        if (flow.Way is not { } way)
            return true;

        var time = flow.Time + Math.Min(frameTime * 1000, MostGone);
        var at = way.At(time, out var arrived);
        var frame = arrived ? null : FrameOf(worn.Variant, at);
        var here = frame == null || BakePose(worn.Variant, frame);
        if (!here)
        {
            shows = Same(worn);
            flow.Late += frameTime;
            // One that moves can't stand about for it.
            if (!flow.Hurries && !frame!.Failed && flow.Late < MostLate)
                return false;
        }
        else
        {
            shows = frame;
            flow.Late = 0;
        }

        (flow.Time, flow.At, flow.Arrived) = (time, at, arrived);
        return arrived;
    }

    /// <summary>The frame of a body somewhere among its poses, or null where it stands.</summary>
    private static BodyRigPosed? FrameOf(BodyRigVariant variant, BodyRigPoint at)
    {
        if (at.Pose < 0 || variant.Rig.Animation(BodyRigTrigger.Pose, at.Pose) is not { } pose)
            return null;

        var frame = pose.FrameAt(at.Time);
        return PosedOf(variant, BodyRigTrigger.Pose, at.Pose, frame < 0 ? pose.Frames.Count - 1 : frame);
    }

    private static BodyRigPosed? PosedOf(BodyRigVariant variant, BodyRigTrigger trigger, int number, int index)
    {
        foreach (var posed in variant.Poses)
        {
            if (posed.Trigger == trigger && posed.Number == number && posed.Index == index)
                return posed;
        }

        return null;
    }

    /// <summary>A frame once its art is here, and until then the one shown already; null for standing.</summary>
    private BodyRigPosed? Here(Worn worn, BodyRigPosed? frame)
    {
        return frame == null || BakePose(worn.Variant, frame) ? frame : Same(worn);
    }

    /// <summary>The frame shown already, which is still wanted.</summary>
    private BodyRigPosed? Same(Worn worn)
    {
        if (worn.Posed != null)
            BakePose(worn.Variant, worn.Posed);

        return worn.Posed;
    }

    /// <summary>The frame of a walk or the talk after some more of it.</summary>
    /// <param name="covered">The tiles gone, which a walk with a stride goes by; less than 0 for backwards.</param>
    /// <param name="time">The seconds gone, which all else goes by; likewise.</param>
    private BodyRigPosed? Cycle(Worn worn, BodyRigTrigger trigger, int number, float covered, float time)
    {
        if (worn.Variant.Rig.Animation(trigger, number) is not { Length: > 0 } animation)
            return null;

        var flow = worn.Flow;
        if (flow.Cycles != trigger)
            (flow.Cycles, flow.Round) = (trigger, 0);

        // A walk goes on from where a run was, and a run from where the walk was.
        flow.Round += animation.Stride > 0 ? covered * EyeManager.PixelsPerMeter / animation.Stride : time * 1000 / animation.Length;
        flow.Round -= Math.Floor(flow.Round);
        return Here(worn, PosedOf(worn.Variant, trigger, number, animation.FrameAt(flow.Round * animation.Length)));
    }

    /// <summary>How far a body went over what it stands on since it was last asked, in tiles; less than 0 against the way it faces.</summary>
    private float Cover(EntityUid uid, Flow flow, float frameTime)
    {
        var xform = Transform(uid);
        var before = flow.Ground;
        flow.Ground = (xform.ParentUid, xform.LocalPosition);
        if (before is not { } last || last.Parent != xform.ParentUid)
            return 0;

        var gone = xform.LocalPosition - last.At;
        var covered = gone.Length();
        if (covered > frameTime * MostSpeed + MostSlip)
            return 0;

        // Sideways is forwards.
        return Vector2.Dot(gone, xform.LocalRotation.ToWorldVec()) < -covered / 2 ? -covered : covered;
    }

    /// <summary>
    /// Finds out whether a body that goes somewhere walks or runs, and how far its feet go on. On a slow line the server's word
    /// pulls one back a little over and over, which is neither speed nor a step back: it goes on once it has made up for that.
    /// </summary>
    /// <param name="speed">How fast it means to go, and so the most it is taken to.</param>
    private static float Hasten(Flow flow, float covered, float speed, float frameTime)
    {
        if (!flow.Walks)
            (flow.Walks, flow.Speed, flow.Runs, flow.Backwards, flow.Against, flow.Owed) = (true, speed, speed >= RunFrom, false, 0, 0);
        else if (frameTime > 0)
        {
            var part = Math.Min(MostPart, frameTime / SpeedTime);
            if (covered != 0)
                flow.Against += ((covered < 0 ? 1 : 0) - flow.Against) * part;

            // Each pull is short, so one that goes backwards does so most of the time.
            var backwards = flow.Against > (flow.Backwards ? 1 - MostlyBack : MostlyBack);
            if (backwards != flow.Backwards)
                (flow.Backwards, flow.Owed) = (backwards, 0);

            if (covered == 0 || covered < 0 == backwards)
                flow.Speed += (Math.Min(Math.Abs(covered) / frameTime, speed) - flow.Speed) * part;
        }

        flow.Runs = flow.Speed >= RunFrom || flow.Runs && flow.Speed >= WalkBelow;
        var way = flow.Backwards ? -1 : 1;
        var on = covered * way - flow.Owed;
        flow.Owed = Math.Clamp(-on, 0, MostSlip);
        return Math.Max(0, on) * way;
    }

    /// <summary>Whether a humanoid goes somewhere on its feet, how fast next to a human's run, and in tiles a second.</summary>
    private bool IsMoving(EntityUid uid, out float pace, out float speed)
    {
        pace = 1;
        speed = MovementSpeedModifierComponent.DefaultBaseSprintSpeed;
        if (!TryComp<InputMoverComponent>(uid, out var mover)
            || (SharedMoverController.GetNormalizedMovement(mover.HeldMoveButtons) & MoveButtons.AnyDirection) == MoveButtons.None
            || !_actionBlocker.CanMove(uid, mover)
            || _standing.IsDown(uid)
            || _buckle.IsBuckled(uid)
            || _gravity.IsWeightless(uid))
        {
            return false;
        }

        if (TryComp<MovementSpeedModifierComponent>(uid, out var modifier))
        {
            speed = mover.Sprinting ? modifier.CurrentSprintSpeed : modifier.CurrentWalkSpeed;
            pace = PaceAt(speed);
        }

        return true;
    }

    /// <summary>The frame of a doll that shows an animation whatever it does.</summary>
    private BodyRigPosed? Act(Worn worn, BodyRigTrigger trigger, int number, int? frame, float frameTime)
    {
        if (trigger == BodyRigTrigger.Loop)
            return null;

        if (frame is { } only)
            return Here(worn, PosedOf(worn.Variant, trigger, number, only));

        if (trigger == BodyRigTrigger.Pose)
            return Rehearse(worn, number, frameTime);

        var ground = trigger == BodyRigTrigger.Walk ? frameTime * DollSpeed(BodyRigData.GaitOf(number)) : 0;
        return Cycle(worn, trigger, number, ground, frameTime);
    }

    /// <summary>The frame of a doll that goes into a pose from wherever it is, and then out of it and in again, over and over.</summary>
    private BodyRigPosed? Rehearse(Worn worn, int number, float frameTime)
    {
        var flow = worn.Flow;
        if (worn.Variant.Rig.Animation(BodyRigTrigger.Pose, number) is not { } pose)
        {
            flow.Stand();
            return null;
        }

        if (flow.Rehearsed != number)
        {
            (flow.Rehearsed, flow.Paused) = (number, 0);
            Lead(number);
        }

        if (!Go(worn, frameTime, out var shows))
            return shows;

        // One that starts over does so by itself.
        flow.Paused += frameTime * 1000;
        if (flow.Paused > Pause && (pose.Play != BodyRigPlay.Loop || flow.At.Pose != number))
        {
            flow.Paused = 0;
            Lead(flow.At.Pose == number ? pose.From : number);
        }

        return Here(worn, FrameOf(worn.Variant, flow.At));

        void Lead(int goal)
        {
            flow.Set(BodyRigFlow.To(worn.Variant.Nodes, flow.At, goal, false), false);
        }
    }

    /// <summary>
    /// The frames a body may show soon, those it needs first in front, each once: what is left of its way, how it walks where it
    /// goes, its pose and those next to that. For the player's own body, all others after them.
    /// </summary>
    private IEnumerable<BodyRigPosed> Ahead(EntityUid uid, Worn worn)
    {
        var given = new HashSet<BodyRigPosed>();
        foreach (var posed in Coming(uid, worn))
        {
            if (given.Add(posed))
                yield return posed;
        }
    }

    private IEnumerable<BodyRigPosed> Coming(EntityUid uid, Worn worn)
    {
        var (variant, flow) = (worn.Variant, worn.Flow);
        var nodes = variant.Nodes;
        var groups = new List<IEnumerable<BodyRigPosed>>();
        if (_animate)
        {
            groups.Add(Left(variant, flow));
            TryComp<BodyRigPosesComponent>(uid, out var poses);
            var goal = poses?.Pose ?? -1;
            var runs = IsMoving(uid, out _, out var speed) ? speed >= RunFrom : TryComp<InputMoverComponent>(uid, out var mover) && mover.Sprinting;
            AddWalks(poses == null ? -1 : BodyRigPoseSystem.Kept(poses, goal));
            if (goal >= 0)
            {
                groups.Add(FramesOf(variant, BodyRigTrigger.Pose, goal));
                for (var pose = 0; pose < nodes.Count; pose++)
                {
                    if (nodes[pose].From == goal || goal < nodes.Count && nodes[goal].From == pose)
                        groups.Add(FramesOf(variant, BodyRigTrigger.Pose, pose));
                }
            }

            if (_players.LocalEntity == uid)
            {
                for (var pose = -1; pose < nodes.Count; pose++)
                {
                    AddWalks(pose);
                }

                // Those struck from the standing body first, and then on from them.
                for (var depth = 1; depth <= nodes.Count; depth++)
                {
                    for (var pose = 0; pose < nodes.Count; pose++)
                    {
                        if (BodyRigFlow.Chain(nodes, pose).Count == depth)
                            groups.Add(FramesOf(variant, BodyRigTrigger.Pose, pose));
                    }
                }

                groups.Add(FramesOf(variant, BodyRigTrigger.Talk, 0));
            }

            void AddWalks(int pose)
            {
                groups.Add(FramesOf(variant, BodyRigTrigger.Walk, BodyRigData.WalkOf(pose, runs ? BodyRigGait.Run : BodyRigGait.Walk)));
                groups.Add(FramesOf(variant, BodyRigTrigger.Walk, BodyRigData.WalkOf(pose, runs ? BodyRigGait.Walk : BodyRigGait.Run)));
            }
        }

        foreach (var group in groups)
        {
            foreach (var posed in group)
            {
                yield return posed;
            }
        }
    }

    private static IEnumerable<BodyRigPosed> FramesOf(BodyRigVariant variant, BodyRigTrigger trigger, int number)
    {
        foreach (var posed in variant.Poses)
        {
            if (posed.Trigger == trigger && posed.Number == number)
                yield return posed;
        }
    }

    /// <summary>The frames on what is left of a body's way, in the order they come.</summary>
    private static IEnumerable<BodyRigPosed> Left(BodyRigVariant variant, Flow flow)
    {
        if (flow.Arrived || flow.Way is not { } way)
            yield break;

        var gone = flow.Time;
        foreach (var leg in way.Legs)
        {
            gone -= leg.Takes;
            if (gone >= 0 || leg.Pose < 0)
                continue;

            var from = gone + leg.Takes > 0 ? leg.From + (leg.To - leg.From) * (gone + leg.Takes) / leg.Takes : leg.From;
            var first = FrameOf(variant, new BodyRigPoint(leg.Pose, from));
            var last = FrameOf(variant, new BodyRigPoint(leg.Pose, leg.To));
            if (first == null || last == null)
                continue;

            for (var i = first.Index; ; i += Math.Sign(last.Index - i))
            {
                if (PosedOf(variant, BodyRigTrigger.Pose, leg.Pose, i) is { } posed)
                    yield return posed;

                if (i == last.Index)
                    break;
            }
        }
    }

    /// <summary>Where a body is among its poses and in its walk, as it is drawn.</summary>
    private sealed class Flow
    {
        /// <summary>The way it is on, how far along it is, in milliseconds, and where that is.</summary>
        public BodyRigWay? Way;

        public double Time;
        public BodyRigPoint At = BodyRigPoint.Standing;

        /// <summary>Whether it is where it goes.</summary>
        public bool Arrived = true;

        /// <summary>Whether it moves, and so doesn't wait for art.</summary>
        public bool Hurries;

        /// <summary>How long it has waited for that, in seconds.</summary>
        public float Late;

        /// <summary>What the server said last.</summary>
        public (TimeSpan Start, int Pose, bool Hurries, bool AtOnce)? Led;

        /// <summary>The pose a doll plays, and how long it has rested in or out of it, in milliseconds.</summary>
        public int? Rehearsed;

        public float Paused;

        /// <summary>What it goes through over and over now, if anything, and how much of that is done, from 0 to 1.</summary>
        public BodyRigTrigger? Cycles;

        public double Round;

        /// <summary>Whether it goes somewhere, how fast in tiles a second, and whether that is a run.</summary>
        public bool Walks;

        public float Speed;
        public bool Runs;

        /// <summary>Whether it goes backwards, and how much of the time it lately went against the way it faces, from 0 to 1.</summary>
        public bool Backwards;

        public float Against;

        /// <summary>The tiles it was pulled back by and hasn't gone again yet.</summary>
        public float Owed;

        /// <summary>What it stood on and where when that was last looked at.</summary>
        public (EntityUid Parent, Vector2 At)? Ground;

        public void Set(BodyRigWay way, bool hurries, double time = 0)
        {
            (Way, Hurries, Late) = (way, hurries, 0);
            Time = Math.Max(0, time);
            At = way.At(Time, out Arrived);
        }

        /// <summary>Forgets the poses.</summary>
        public void Stand()
        {
            (Way, At, Arrived, Led, Rehearsed) = (null, BodyRigPoint.Standing, true, null, null);
        }

        /// <summary>Has the next walk start with its first step.</summary>
        public void Rest()
        {
            (Walks, Cycles, Round) = (false, null, 0);
        }
    }
}
