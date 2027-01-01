using Content.Shared._WG.BodyRig;
using Content.Shared.Movement.Components;

namespace Content.Client._WG.BodyRig;

// Dolls that go somewhere. They stand on nothing, so whoever has one says how far it went, and everything else is as for
// somebody who holds a move key.
public sealed partial class BodyRigSystem
{
    /// <summary>The dolls that go somewhere.</summary>
    private readonly Dictionary<EntityUid, DollWalk> _walked = new();

    private sealed class DollWalk
    {
        public int Pose;
        public float Speed;

        /// <summary>The tiles and the seconds it is still to go, and the seconds it went when it was last looked at.</summary>
        public float Tiles;

        public float Time;
        public float Took;

        /// <summary>How many tiles it went in all.</summary>
        public double Gone;

        /// <summary>The walk it goes with, or null while it has none or is on its way into its pose.</summary>
        public int? Walk;

        /// <summary>Whether it was in its pose already.</summary>
        public bool Posed;
    }

    /// <summary>Has a doll go some way the next time it is seen to, as its wearer would, until it is told to do something else.</summary>
    /// <param name="pose">The pose it moves in, or -1 for none.</param>
    /// <param name="tiles">How far it goes.</param>
    /// <param name="speed">How fast it means to, in tiles a second.</param>
    /// <param name="time">How long that takes, in seconds.</param>
    public void WalkDoll(EntityUid uid, int pose, float tiles, float speed, float time)
    {
        if (!_walked.TryGetValue(uid, out var walk) || walk.Pose != pose)
        {
            _shown.Remove(uid);
            _walked[uid] = walk = new DollWalk { Pose = pose, Gone = walk?.Gone ?? 0 };
        }

        walk.Speed = speed;
        walk.Tiles += tiles;
        walk.Time += time;
    }

    /// <summary>How far a doll went, and where it is in its walk; null for one that <see cref="WalkDoll"/> wasn't used on.</summary>
    public BodyRigDollWalk? WalkOf(EntityUid uid)
    {
        return _walked.TryGetValue(uid, out var walk)
            ? new BodyRigDollWalk(walk.Gone, walk.Walk, _worn.TryGetValue(uid, out var worn) ? worn.Flow.Round : 0)
            : null;
    }

    /// <summary>How fast the frames of a body play that go by time, next to how fast they are at a human's run.</summary>
    /// <param name="speed">How fast it goes, in tiles a second.</param>
    public static float PaceAt(float speed)
    {
        return Math.Clamp(speed / MovementSpeedModifierComponent.DefaultBaseSprintSpeed, SlowestPlay, FastestPlay);
    }

    /// <summary>Takes a doll on as far as it was told to go.</summary>
    private static (float Tiles, float Time) Take(DollWalk walk)
    {
        var gone = (walk.Tiles, walk.Time);
        walk.Took = walk.Time;
        walk.Gone += walk.Tiles;
        (walk.Tiles, walk.Time) = (0, 0);
        return gone;
    }

    /// <summary>The frame of a doll that goes somewhere.</summary>
    private BodyRigPosed? WalkDoll(EntityUid uid, Worn worn, DollWalk walk, float tiles, float time)
    {
        var flow = worn.Flow;
        walk.Walk = null;
        if (flow.Rehearsed != walk.Pose)
        {
            // Its body is made anew with every edit, which is no reason to strike the pose again.
            if (walk.Posed)
                flow.At = BodyRigFlow.Rest(worn.Variant.Nodes, walk.Pose);

            flow.Rehearsed = walk.Pose;
            flow.Set(BodyRigFlow.To(worn.Variant.Nodes, flow.At, walk.Pose, true), true);
        }

        if (!Go(worn, time, out var shows))
        {
            flow.Rest();
            return shows;
        }

        walk.Posed = true;
        var posed = Walk(uid, worn, tiles, walk.Speed, PaceAt(walk.Speed), time);
        walk.Walk = worn.Variant.Rig.WalkFor(flow.At.Pose, flow.Runs ? BodyRigGait.Run : BodyRigGait.Walk);
        return posed;
    }
}

/// <summary>Where a doll is that goes somewhere.</summary>
/// <param name="Gone">How many tiles it went in all.</param>
/// <param name="Walk">The number of the walk it goes with; null while it has none, or while it takes up its pose.</param>
/// <param name="Round">How much of a round of that is done, from 0 to 1.</param>
public readonly record struct BodyRigDollWalk(double Gone, int? Walk, double Round);
