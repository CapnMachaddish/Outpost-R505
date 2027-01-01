using System.Linq;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Mobs;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Standing;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._WG.BodyRig;

/// <summary>
/// Gives a humanoid an action for each pose its player made for its custom body and each loop played by one, and keeps
/// track of the pose it goes to or holds and the loops that play. Both are only looks: the client draws them (its BodyRigSystem),
/// and works out the ways between poses by itself (<see cref="BodyRigFlow"/>).
/// </summary>
public sealed partial class BodyRigPoseSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedActionsSystem _actions = default!;

    /// <summary>The action of a pose or a loop is this and its number, from 1; the loops are numbered after the poses.</summary>
    private const string ActionPrefix = "WGActionBodyRigPose";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BodyRigPosesComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<BodyRigPosesComponent, BodyRigPoseActionEvent>(OnAction);
        SubscribeLocalEvent<BodyRigPosesComponent, MoveInputEvent>(OnMoveInput);
        SubscribeLocalEvent<BodyRigPosesComponent, DownedEvent>(OnDowned);
        SubscribeLocalEvent<BodyRigPosesComponent, StoodEvent>(OnStood);
        SubscribeLocalEvent<BodyRigPosesComponent, MobStateChangedEvent>(OnMobStateChanged);
    }

    /// <summary>Poses and loops that end by themselves, and poses left by moving, which may be possible only a while after the key was pressed.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<BodyRigPosesComponent>();
        while (query.MoveNext(out var uid, out var poses))
        {
            // What others do is only known from the server.
            if (!IsMine(uid))
                continue;

            if (Held(poses) is { Node: { Play: BodyRigPlay.Once } once })
            {
                PointOf(poses, _timing.CurTime, out var over);
                if (over)
                    Lead((uid, poses), once.From, false);
            }

            var goes = poses.Pose >= 0 || (_timing.CurTime - poses.Start).TotalMilliseconds < WayOf(poses).Length;
            if (goes && IsMoving(uid))
                Hurry((uid, poses));

            for (var i = 0; i < poses.Loops.Count; i++)
            {
                if (poses.Playing[i] is { } start && poses.Loops[i].Ends is { } over && _timing.CurTime >= start + over)
                    SetLoop((uid, poses), i, false);
            }
        }
    }

    /// <summary>The pose a humanoid holds or is on the way to, or null.</summary>
    public static BodyRigPoseInfo? Held(BodyRigPosesComponent poses)
    {
        return poses.Pose >= 0 && poses.Pose < poses.Poses.Count ? poses.Poses[poses.Pose] : null;
    }

    /// <summary>The way a body is on, or was last.</summary>
    public static BodyRigWay WayOf(BodyRigPosesComponent poses)
    {
        if (poses.Way is { } known && (known.From, known.Pose, known.Hurries) == (poses.From, poses.Pose, poses.Hurries))
            return known.Way;

        var way = BodyRigFlow.To(NodesOf(poses), poses.From, poses.Pose, poses.Hurries);
        poses.Way = (poses.From, poses.Pose, poses.Hurries, way);
        return way;
    }

    /// <summary>Where a body is among its poses at some time.</summary>
    /// <param name="arrived">Whether it is where it goes.</param>
    public static BodyRigPoint PointOf(BodyRigPosesComponent poses, TimeSpan time, out bool arrived)
    {
        return WayOf(poses).At((time - poses.Start).TotalMilliseconds, out arrived);
    }

    /// <summary>What the ways between a body's poses go by.</summary>
    public static List<BodyRigNode> NodesOf(BodyRigPosesComponent poses)
    {
        return poses.Poses.ConvertAll(pose => pose.Node);
    }

    /// <summary>Whether a humanoid is told to go somewhere and can.</summary>
    private bool IsMoving(EntityUid uid)
    {
        return TryComp<InputMoverComponent>(uid, out var mover)
               && (SharedMoverController.GetNormalizedMovement(mover.HeldMoveButtons) & MoveButtons.AnyDirection) != MoveButtons.None
               && _blocker.CanMove(uid, mover);
    }

    /// <summary>Whether this side says what a humanoid does: the server, or the client of the one that is played there.</summary>
    private bool IsMine(EntityUid uid)
    {
        return _net.IsServer || _player.LocalEntity == uid;
    }

    /// <summary>When one of a body's loops was played with its action, by its place among them all; null while it isn't.</summary>
    public static TimeSpan? PlayedSince(BodyRigPosesComponent poses, int number)
    {
        var index = poses.Loops.FindIndex(loop => loop.Number == number);
        return index >= 0 ? poses.Playing[index] : null;
    }

    /// <summary>Gives a humanoid the poses of its body, the loops its player plays and an action for each; none for no body.</summary>
    /// <param name="raised">Whether its player's account has the raised limits, which go past the settings.</param>
    public void SetPoses(EntityUid uid, BodyRigData? rig, bool raised = false)
    {
        var infos = new List<BodyRigPoseInfo>();
        var loops = new List<BodyRigLoopInfo>();
        var loop = 0;
        var animated = _cfg.GetCVar(BodyRigCVars.MaxFrames) > 0;
        // One with more than an ordinary account may have was made with them, whoever wears it.
        var caps = (BodyRigRules.Limits.Default with
        {
            MaxLoops = _cfg.GetCVar(BodyRigCVars.MaxLoops),
            MaxPoses = _cfg.GetCVar(BodyRigCVars.MaxPoses),
            Raised = raised || rig != null && BodyRigCaps.Ordinary.IsExceededBy(rig),
        }).Caps;
        var mostLoops = animated ? caps.Loops : 0;
        var mostPoses = animated ? caps.Poses : 0;
        foreach (var animation in rig?.Animations ?? new List<BodyRigAnimation>())
        {
            var name = animation.Name.Replace("[", "").Replace("]", "").Trim();
            TimeSpan? ends = animation.Play == BodyRigPlay.Once ? TimeSpan.FromMilliseconds(animation.Length) : null;
            if (animation.Trigger == BodyRigTrigger.Pose && infos.Count < mostPoses)
                infos.Add(new BodyRigPoseInfo(name, animation.Stays, BodyRigNode.Of(animation)));

            if (animation.Trigger != BodyRigTrigger.Loop)
                continue;

            if (animation.When == BodyRigWhen.Button && loop < mostLoops)
                loops.Add(new BodyRigLoopInfo(name, loop, animation.Part, ends));

            loop++;
        }

        // A body fitted again keeps its actions where its player put them.
        if (TryComp<BodyRigPosesComponent>(uid, out var known))
        {
            if (known.Poses.SequenceEqual(infos) && known.Loops.SequenceEqual(loops))
                return;

            RemComp(uid, known);
        }

        if (infos.Count == 0 && loops.Count == 0)
            return;

        var poses = AddComp<BodyRigPosesComponent>(uid);
        poses.Poses = infos;
        poses.Loops = loops;
        foreach (var info in infos)
        {
            AddAction((uid, poses), info.Name);
        }

        foreach (var info in loops)
        {
            poses.Playing.Add(null);
            AddAction((uid, poses), info.Name);
        }

        Dirty(uid, poses);
    }

    private void AddAction(Entity<BodyRigPosesComponent> ent, string name)
    {
        if (_actions.AddAction(ent, new EntProtoId($"{ActionPrefix}{ent.Comp.Actions.Count + 1}")) is not { } action)
            return;

        if (name.Length > 0)
            _meta.SetEntityName(action, name);

        ent.Comp.Actions.Add(action);
    }

    private void OnShutdown(Entity<BodyRigPosesComponent> ent, ref ComponentShutdown args)
    {
        if (_net.IsClient)
            return;

        foreach (var action in ent.Comp.Actions)
        {
            _actions.RemoveAction(ent.Owner, action);
            QueueDel(action);
        }
    }

    private void OnAction(Entity<BodyRigPosesComponent> ent, ref BodyRigPoseActionEvent args)
    {
        var loop = args.Pose - ent.Comp.Poses.Count;
        if (args.Handled || args.Pose < 0 || loop >= ent.Comp.Loops.Count)
            return;

        args.Handled = true;
        if (loop >= 0)
        {
            SetLoop(ent, loop, ent.Comp.Playing[loop] == null);
            return;
        }

        var goal = ent.Comp.Pose == args.Pose ? ent.Comp.Poses[args.Pose].Node.From : args.Pose;
        var moves = IsMoving(ent);
        Lead(ent, moves ? Kept(ent.Comp, goal) : goal, moves);
    }

    private void OnMoveInput(Entity<BodyRigPosesComponent> ent, ref MoveInputEvent args)
    {
        if (args.HasDirectionalMovement && IsMine(ent) && _blocker.CanMove(ent))
            Hurry(ent);
    }

    private void OnDowned(Entity<BodyRigPosesComponent> ent, ref DownedEvent args)
    {
        End(ent);
    }

    private void OnStood(Entity<BodyRigPosesComponent> ent, ref StoodEvent args)
    {
        End(ent);
    }

    private void OnMobStateChanged(Entity<BodyRigPosesComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive)
            return;

        Drop(ent);
        for (var i = 0; i < ent.Comp.Loops.Count; i++)
        {
            SetLoop(ent, i, false);
        }
    }

    /// <summary>Has a body that falls or gets up stand at once, unless its pose stays whatever it does.</summary>
    private void End(Entity<BodyRigPosesComponent> ent)
    {
        if (Held(ent.Comp) is not { Stays: true })
            Drop(ent);
    }

    /// <summary>The nearest pose that is kept while the body moves, from one on towards the standing body; -1 for that.</summary>
    public static int Kept(BodyRigPosesComponent poses, int pose)
    {
        for (var steps = 0; steps < poses.Poses.Count && pose >= 0 && pose < poses.Poses.Count; steps++)
        {
            if (poses.Poses[pose].Stays)
                return pose;

            pose = poses.Poses[pose].Node.From;
        }

        return -1;
    }

    /// <summary>Has a body that moves go where it can walk, quickly.</summary>
    private void Hurry(Entity<BodyRigPosesComponent> ent)
    {
        Lead(ent, Kept(ent.Comp, ent.Comp.Pose), true);
    }

    /// <summary>Has a body go to a pose from wherever it is.</summary>
    private void Lead(Entity<BodyRigPosesComponent> ent, int pose, bool hurries)
    {
        var at = PointOf(ent.Comp, _timing.CurTime, out var arrived);
        if (ent.Comp.Pose == pose && (arrived || ent.Comp.Hurries == hurries))
            return;

        Set(ent, at, pose, hurries, false);
    }

    /// <summary>Has a body stand, without a way there.</summary>
    private void Drop(Entity<BodyRigPosesComponent> ent)
    {
        PointOf(ent.Comp, _timing.CurTime, out var arrived);
        if (ent.Comp.Pose >= 0 || !arrived)
            Set(ent, BodyRigPoint.Standing, -1, false, true);
    }

    private void Set(Entity<BodyRigPosesComponent> ent, BodyRigPoint from, int pose, bool hurries, bool atOnce)
    {
        ent.Comp.From = from;
        ent.Comp.Pose = pose;
        ent.Comp.Hurries = hurries;
        ent.Comp.AtOnce = atOnce;
        ent.Comp.Start = _timing.CurTime;
        Dirty(ent);
        for (var i = 0; i < ent.Comp.Actions.Count && i < ent.Comp.Poses.Count; i++)
        {
            _actions.SetToggled(ent.Comp.Actions[i], i == pose);
        }
    }

    private void SetLoop(Entity<BodyRigPosesComponent> ent, int loop, bool plays)
    {
        if (ent.Comp.Playing[loop] != null == plays)
            return;

        // A part shows one loop at a time, so its other actions are put out.
        for (var i = 0; i < ent.Comp.Loops.Count && plays; i++)
        {
            if (i != loop && ent.Comp.Loops[i].Part == ent.Comp.Loops[loop].Part)
                SetLoop(ent, i, false);
        }

        ent.Comp.Playing[loop] = plays ? _timing.CurTime : null;
        Dirty(ent);
        var action = ent.Comp.Poses.Count + loop;
        if (action < ent.Comp.Actions.Count)
            _actions.SetToggled(ent.Comp.Actions[action], plays);
    }
}
