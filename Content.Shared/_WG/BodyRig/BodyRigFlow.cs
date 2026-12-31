using System.Linq;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.BodyRig;

/// <summary>What the way from one pose to another goes by of each. A body's poses are a tree with the standing body at its root.</summary>
/// <param name="From">The pose it is struck from, by its place among the poses; -1 for the standing body.</param>
/// <param name="Way">How long it takes to get to its last frame, in milliseconds; 0 for one that starts over, which is held from its first.</param>
/// <param name="Length">How long all of its frames take.</param>
[Serializable, NetSerializable]
public readonly record struct BodyRigNode(int From, BodyRigPlay Play, int Way, int Length)
{
    public static BodyRigNode Of(BodyRigAnimation pose)
    {
        var length = pose.Length;
        return new BodyRigNode(pose.From, pose.Play, pose.Play == BodyRigPlay.Loop || pose.Frames.Count == 0 ? 0 : length - pose.Frames[^1].Time, length);
    }
}

/// <summary>Where a body is among its poses.</summary>
/// <param name="Pose">The pose it is in, on the way in or out or held; -1 for the standing body.</param>
/// <param name="Time">How far into it, in milliseconds.</param>
[Serializable, NetSerializable]
public readonly record struct BodyRigPoint(int Pose, double Time)
{
    public static readonly BodyRigPoint Standing = new(-1, 0);
}

/// <summary>
/// The way from anywhere among a body's poses to one of them: out of poses, their frames backwards, up to the last one both have
/// in common, and then in. The server and every client work it out from the same few numbers, so nothing is sent on the way.
/// </summary>
public static class BodyRigFlow
{
    /// <summary>How much faster the way out of a pose is than the way in.</summary>
    public const double OutPace = 1.5;

    /// <summary>The most the whole way takes for a body that moves, in milliseconds.</summary>
    public const double HurryTime = 250;

    /// <summary>The most a pose shows its last frame when it is only passed, in milliseconds. The standing body shows as long.</summary>
    public const double PassTime = 80;

    /// <summary>How a body is in a pose it has got to.</summary>
    public static BodyRigPoint Rest(IReadOnlyList<BodyRigNode> poses, int pose)
    {
        return Has(poses, pose) ? new BodyRigPoint(pose, poses[pose].Way) : BodyRigPoint.Standing;
    }

    /// <summary>The poses from the standing body to one, which is the last.</summary>
    public static List<int> Chain(IReadOnlyList<BodyRigNode> poses, int pose)
    {
        var chain = new List<int>();
        // Those not validated yet may form a loop.
        while (Has(poses, pose) && !chain.Contains(pose))
        {
            chain.Add(pose);
            pose = poses[pose].From;
        }

        chain.Reverse();
        return chain;
    }

    /// <param name="hurries">Whether the body moves, so that it has to be quick.</param>
    public static BodyRigWay To(IReadOnlyList<BodyRigNode> poses, BodyRigPoint from, int goal, bool hurries)
    {
        var way = new BodyRigWay();
        goal = Has(poses, goal) ? goal : -1;
        var at = from.Pose == -1 || Has(poses, from.Pose) ? from : BodyRigPoint.Standing;
        // Whether it comes to where it is from a pose struck from there, and hasn't shown it yet.
        var passes = false;
        if (at.Pose >= 0 && poses[at.Pose].Play == BodyRigPlay.Once)
        {
            var length = poses[at.Pose].Length;
            var left = Math.Max(0, length - at.Time);
            var ends = at.Pose == goal;
            way.Add(at.Pose, at.Time, length, ends ? left : Math.Min(left, HurryTime), !ends);
            var before = poses[at.Pose].From;
            if (ends)
                return way.Finish(Rest(poses, before), Runs(poses, before), hurries);

            at = End(poses, before);
            passes = true;
        }

        var chain = Chain(poses, goal);
        for (var steps = 0; at.Pose >= 0 && !chain.Contains(at.Pose); steps++)
        {
            if (poses[at.Pose].Play != BodyRigPlay.Loop)
                way.Add(at.Pose, at.Time, 0, at.Time / OutPace);

            at = End(poses, steps < poses.Count ? poses[at.Pose].From : -1);
            passes = true;
        }

        var held = Runs(poses, at.Pose);
        if (at.Pose == goal)
        {
            var rest = Rest(poses, goal);
            if (!passes && !held && at.Time < rest.Time)
                way.Add(goal, at.Time, rest.Time, rest.Time - at.Time);

            return way.Finish(held && !passes ? at : rest, held, hurries);
        }

        var end = End(poses, at.Pose);
        if (passes)
            way.Add(at.Pose, end.Time, end.Time, PassOf(poses, at.Pose));
        else if (!held && at.Time != Rest(poses, at.Pose).Time)
            way.Add(at.Pose, at.Time, end.Time, Math.Max(0, end.Time - at.Time));

        for (var i = chain.IndexOf(at.Pose) + 1; i < chain.Count; i++)
        {
            var pose = poses[chain[i]];
            if (chain[i] != goal)
                way.Add(chain[i], 0, End(poses, chain[i]).Time, End(poses, chain[i]).Time);
            else if (pose.Play == BodyRigPlay.Hold)
                way.Add(goal, 0, pose.Way, pose.Way);
            else if (pose.Play == BodyRigPlay.Once)
                way.Add(goal, 0, pose.Length, pose.Length, false);
        }

        // One that ends does so in the pose it is struck from.
        var last = poses[goal].Play == BodyRigPlay.Once ? poses[goal].From : goal;
        return way.Finish(Rest(poses, last), Runs(poses, last), hurries);
    }

    private static bool Has(IReadOnlyList<BodyRigNode> poses, int pose)
    {
        return pose >= 0 && pose < poses.Count;
    }

    private static bool Runs(IReadOnlyList<BodyRigNode> poses, int pose)
    {
        return Has(poses, pose) && poses[pose].Play == BodyRigPlay.Loop;
    }

    private static double PassOf(IReadOnlyList<BodyRigNode> poses, int pose)
    {
        return Has(poses, pose) ? Math.Min(PassTime, poses[pose].Length - (Runs(poses, pose) ? 0 : poses[pose].Way)) : PassTime;
    }

    /// <summary>The last of a pose that is only passed, on the way to one struck from it or back from there.</summary>
    private static BodyRigPoint End(IReadOnlyList<BodyRigNode> poses, int pose)
    {
        if (!Has(poses, pose))
            return new BodyRigPoint(-1, PassTime);

        // One that starts over shows its last frame still.
        return new BodyRigPoint(pose, Runs(poses, pose) ? Math.Max(0, poses[pose].Length - 1) : poses[pose].Way + PassOf(poses, pose));
    }
}

/// <summary>A way from <see cref="BodyRigFlow"/>, which says where the body is after some time on it.</summary>
public sealed class BodyRigWay
{
    /// <summary>A stretch of it: some of a pose's time, forwards or backwards, and how long that takes.</summary>
    /// <param name="Hurries">Whether it is on the way to somewhere, and not what the body was asked to play.</param>
    public readonly record struct Leg(int Pose, double From, double To, double Takes, bool Hurries);

    private readonly List<Leg> _legs = new();
    private bool _runs;

    public IReadOnlyList<Leg> Legs => _legs;

    /// <summary>Where it ends.</summary>
    public BodyRigPoint End { get; private set; }

    /// <summary>How long all of it takes, in milliseconds.</summary>
    public double Length { get; private set; }

    internal void Add(int pose, double from, double to, double takes, bool hurries = true)
    {
        if (takes > 0)
            _legs.Add(new Leg(pose, from, to, takes, hurries));
    }

    internal BodyRigWay Finish(BodyRigPoint end, bool runs, bool hurries)
    {
        (End, _runs) = (end, runs);
        var takes = _legs.Where(leg => leg.Hurries).Sum(leg => leg.Takes);
        if (hurries && takes > BodyRigFlow.HurryTime)
        {
            for (var i = 0; i < _legs.Count; i++)
            {
                if (_legs[i].Hurries)
                    _legs[i] = _legs[i] with { Takes = _legs[i].Takes * BodyRigFlow.HurryTime / takes };
            }
        }

        Length = _legs.Sum(leg => leg.Takes);
        return this;
    }

    /// <summary>Where the body is some milliseconds after it set out. A pose that starts over goes on once it is there.</summary>
    public BodyRigPoint At(double time, out bool arrived)
    {
        time = Math.Max(0, time);
        arrived = time >= Length;
        if (arrived)
            return _runs ? End with { Time = End.Time + time - Length } : End;

        foreach (var leg in _legs)
        {
            if (time < leg.Takes)
                return new BodyRigPoint(leg.Pose, leg.From + (leg.To - leg.From) * time / leg.Takes);

            time -= leg.Takes;
        }

        return End;
    }
}
