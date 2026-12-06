using System.Linq;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Mobs;
using Content.Shared.Movement.Events;
using Content.Shared.Standing;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._WG.BodyRig;

/// <summary>
/// Gives a humanoid an action for each pose its player made for its custom body and each loop played by one, and keeps
/// track of the pose it holds and the loops that play. Both are only looks: the client draws them (its BodyRigSystem).
/// </summary>
public sealed partial class BodyRigPoseSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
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

    /// <summary>Poses and loops that end by themselves.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<BodyRigPosesComponent>();
        while (query.MoveNext(out var uid, out var poses))
        {
            if (Held(poses) is { Ends: { } ends } && _timing.CurTime >= poses.Start + ends)
                SetPose((uid, poses), -1);

            for (var i = 0; i < poses.Loops.Count; i++)
            {
                if (poses.Playing[i] is { } start && poses.Loops[i].Ends is { } over && _timing.CurTime >= start + over)
                    SetLoop((uid, poses), i, false);
            }
        }
    }

    /// <summary>The pose a humanoid holds, or null.</summary>
    public static BodyRigPoseInfo? Held(BodyRigPosesComponent poses)
    {
        return poses.Pose >= 0 && poses.Pose < poses.Poses.Count ? poses.Poses[poses.Pose] : null;
    }

    /// <summary>When one of a body's loops was played with its action, by its place among them all; null while it isn't.</summary>
    public static TimeSpan? PlayedSince(BodyRigPosesComponent poses, int number)
    {
        var index = poses.Loops.FindIndex(loop => loop.Number == number);
        return index >= 0 ? poses.Playing[index] : null;
    }

    /// <summary>Gives a humanoid the poses of its body, the loops its player plays and an action for each; none for no body.</summary>
    public void SetPoses(EntityUid uid, BodyRigData? rig)
    {
        var infos = new List<BodyRigPoseInfo>();
        var loops = new List<BodyRigLoopInfo>();
        var loop = 0;
        var animated = _cfg.GetCVar(BodyRigCVars.MaxFrames) > 0;
        var mostLoops = animated ? Math.Min(_cfg.GetCVar(BodyRigCVars.MaxLoops), BodyRigRules.MaxLoopsCap) : 0;
        var mostPoses = animated ? Math.Min(_cfg.GetCVar(BodyRigCVars.MaxPoses), BodyRigRules.MaxPosesCap) : 0;
        foreach (var animation in rig?.Animations ?? new List<BodyRigAnimation>())
        {
            var name = animation.Name.Replace("[", "").Replace("]", "").Trim();
            TimeSpan? ends = animation.Play == BodyRigPlay.Once ? TimeSpan.FromMilliseconds(animation.Length) : null;
            if (animation.Trigger == BodyRigTrigger.Pose && infos.Count < mostPoses)
                infos.Add(new BodyRigPoseInfo(name, animation.Stays, ends));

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

        SetPose(ent, ent.Comp.Pose == args.Pose ? -1 : args.Pose);
    }

    private void OnMoveInput(Entity<BodyRigPosesComponent> ent, ref MoveInputEvent args)
    {
        if (args.HasDirectionalMovement && _blocker.CanMove(ent))
            End(ent);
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

        SetPose(ent, -1);
        for (var i = 0; i < ent.Comp.Loops.Count; i++)
        {
            SetLoop(ent, i, false);
        }
    }

    /// <summary>Drops the pose held, unless it stays whatever the body does.</summary>
    private void End(Entity<BodyRigPosesComponent> ent)
    {
        if (Held(ent.Comp) is { Stays: false })
            SetPose(ent, -1);
    }

    private void SetPose(Entity<BodyRigPosesComponent> ent, int pose)
    {
        if (ent.Comp.Pose == pose)
            return;

        ent.Comp.Pose = pose;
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
