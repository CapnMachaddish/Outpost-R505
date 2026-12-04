using Content.Shared._WG.BodyRig;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle;
using Content.Shared.Gravity;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Standing;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Timing;

namespace Content.Client._WG.BodyRig;

// A body's walk, talk and poses. The walk is played here for whoever holds a move key and the talk for whoever was just
// heard speaking, and nothing is sent for either; a pose for whoever the server says holds one. A frame is baked when
// it is first needed, at most one each time the screen is drawn, and the body stands until all of them are here.
// Showing one only swaps the art of layers that are there already, so clothing isn't built again.
public sealed partial class BodyRigSystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    [Dependency] private IGameTiming _timing = default!;

    /// <summary>The most bytes of frames kept baked over all bodies; the least recently wanted goes first.</summary>
    private const long MaxPoseBytes = 128 * 1024 * 1024;

    /// <summary>
    /// How long a frame is kept for whoever wanted it, in seconds. With more of them wanted than fit, some bodies go
    /// without walking, as all of them would be made over and over otherwise.
    /// </summary>
    private const float PoseRest = 2;

    /// <summary>How long a doll waits before it plays a pose that ends again, in milliseconds.</summary>
    private const float Pause = 1000;

    /// <summary>How much slower or faster than at a human's run the frames may play.</summary>
    private const float SlowestPlay = 0.4f;

    private const float FastestPlay = 1.75f;

    /// <summary>
    /// The humanoids that show an animation whatever they do, as dolls: one frame, or all of them when it is null. Null
    /// for one that stands with nothing looping.
    /// </summary>
    private readonly Dictionary<EntityUid, (BodyRigTrigger Trigger, int Number, int? Frame)?> _shown = new();

    private readonly HashSet<BodyRigPosed> _baked = new();

    private bool _animate;

    /// <summary>Whether a frame was baked since the screen was last drawn.</summary>
    private bool _bakedPose;

    /// <summary>Whether no frame could make place for another since the screen was last drawn.</summary>
    private bool _poseFull;

    private long _poseBytes;

    private void InitializeMotion()
    {
        Subs.CVar(_cfg, BodyRigCVars.MaxFrames, frames => _animate = frames > 0, true);
        Subs.CVar(_cfg, BodyRigCVars.MaxLoops, loops => _loop = loops > 0, true);
    }

    /// <summary>Has a doll show one frame of an animation, or play all of them, until <see cref="Stand"/>.</summary>
    /// <param name="number">Which of the trigger's animations it is.</param>
    public void ShowFrames(EntityUid uid, BodyRigTrigger trigger, int? frame = null, int number = 0)
    {
        var shown = (trigger, number, frame);
        if (_shown.TryGetValue(uid, out var before) && before == shown)
            return;

        _shown[uid] = shown;
        if (!_worn.TryGetValue(uid, out var worn))
            return;

        worn.Step = 0;
        worn.Elapsed = 0;
        Array.Fill(worn.LoopTimes, Resting);
    }

    /// <summary>Has a doll stand from now on, with nothing looping.</summary>
    public void Stand(EntityUid uid)
    {
        _shown[uid] = null;
    }

    /// <summary>The frame a humanoid's body is drawn in now, or null while it stands.</summary>
    public BodyRigPosed? PoseOf(EntityUid uid)
    {
        return _worn.TryGetValue(uid, out var worn) ? worn.Posed : null;
    }

    /// <summary>
    /// Has another system change a layer of its own whenever the body shows another frame, and now if it doesn't
    /// stand, until the layer is let go of (<see cref="ReleaseLayer"/>).
    /// </summary>
    public void FollowFrames(EntityUid uid, string key, Action<BodyRigPosed?> change)
    {
        if (!_worn.TryGetValue(uid, out var worn) || worn.Variant.Poses.Count == 0)
            return;

        worn.Followers[key] = change;
        if (worn.Posed != null)
            change(worn.Posed);
    }

    private void UpdateMotion(EntityUid uid, Worn worn, float frameTime)
    {
        if (worn.Variant.Poses.Count == 0)
            return;

        var wanted = Wanted(uid, worn, frameTime);
        if (wanted != worn.Posed)
            Pose(uid, worn, wanted);
    }

    /// <summary>The frame a body should show now, or null for standing.</summary>
    private BodyRigPosed? Wanted(EntityUid uid, Worn worn, float frameTime)
    {
        if (_shown.TryGetValue(uid, out var shown))
        {
            if (shown is not { } doll || doll.Trigger == BodyRigTrigger.Loop)
                return null;

            if (doll.Frame is not { } only)
                return doll.Trigger == BodyRigTrigger.Pose ? Rehearse(worn, doll.Number, frameTime) : Cycle(worn, frameTime, doll.Trigger);

            var pose = worn.Variant.Poses.Find(pose => pose.Trigger == doll.Trigger && pose.Number == doll.Number && pose.Index == only);
            return pose != null && BakePose(worn.Variant, pose) ? pose : null;
        }

        if (_animate && TryComp<BodyRigPosesComponent>(uid, out var poses) && poses.Pose >= 0)
        {
            worn.Step = 0;
            worn.Elapsed = 0;
            return Struck(worn, poses.Pose, (_timing.CurTime - poses.Start).TotalMilliseconds);
        }

        if (_animate && IsMoving(uid, out var speed))
            return Cycle(worn, frameTime * speed, BodyRigTrigger.Walk);

        if (_animate && IsTalking(uid) && Cycle(worn, frameTime, BodyRigTrigger.Talk) is { } talking)
            return talking;

        worn.Step = 0;
        worn.Elapsed = 0;
        return null;
    }

    /// <summary>Makes an animation's frames, and says where they are among the body's; false while some are missing.</summary>
    private bool Ready(BodyRigVariant variant, BodyRigTrigger trigger, int number, out int first, out int count)
    {
        var ready = true;
        first = -1;
        count = 0;
        for (var i = 0; i < variant.Poses.Count; i++)
        {
            var pose = variant.Poses[i];
            if (pose.Trigger != trigger || pose.Number != number)
                continue;

            if (first < 0)
                first = i;

            count++;
            ready &= BakePose(variant, pose);
        }

        return ready && count > 0;
    }

    /// <summary>The frame of a pose some milliseconds after it was struck; null when it is over.</summary>
    private BodyRigPosed? Struck(Worn worn, int number, double time)
    {
        if (!Ready(worn.Variant, BodyRigTrigger.Pose, number, out var first, out _))
            return null;

        var frame = worn.Variant.Rig.Animation(BodyRigTrigger.Pose, number)!.FrameAt(Math.Max(0, time));
        return frame < 0 ? null : worn.Variant.Poses[first + frame];
    }

    /// <summary>The frame of a pose a doll plays, over and over even if the pose ends.</summary>
    private BodyRigPosed? Rehearse(Worn worn, int number, float frameTime)
    {
        if (worn.Variant.Rig.Animation(BodyRigTrigger.Pose, number) is not { } pose)
            return null;

        worn.Elapsed += frameTime;
        var time = worn.Elapsed * 1000;
        if (pose.Play != BodyRigPlay.Loop)
            time %= pose.Length + Pause;

        return Struck(worn, number, time);
    }

    /// <summary>The frame of the walk or the talk after some more time.</summary>
    private BodyRigPosed? Cycle(Worn worn, float time, BodyRigTrigger trigger)
    {
        if (!Ready(worn.Variant, trigger, 0, out var first, out var count))
            return null;

        // At most one lap: after a hitch the frames skip ahead rather than spin here.
        worn.Step %= count;
        worn.Elapsed += time;
        for (var i = 0; i < count; i++)
        {
            var shows = worn.Variant.Poses[first + worn.Step].Time;
            if (worn.Elapsed < shows)
                break;

            worn.Elapsed -= shows;
            worn.Step = (worn.Step + 1) % count;
        }

        return worn.Variant.Poses[first + worn.Step];
    }

    /// <summary>Whether a humanoid goes somewhere on its feet, and how fast next to a human's run.</summary>
    private bool IsMoving(EntityUid uid, out float speed)
    {
        speed = 1;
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
            var current = mover.Sprinting ? modifier.CurrentSprintSpeed : modifier.CurrentWalkSpeed;
            speed = Math.Clamp(current / MovementSpeedModifierComponent.DefaultBaseSprintSpeed, SlowestPlay, FastestPlay);
        }

        return true;
    }

    /// <summary>Puts a body in a frame, or back as it stands.</summary>
    private void Pose(EntityUid uid, Worn worn, BodyRigPosed? posed)
    {
        worn.Posed = posed;
        var sprite = new Entity<SpriteComponent?>(uid, Comp<SpriteComponent>(uid));
        var body = posed?.Body ?? worn.Variant.Body;
        SetArt(sprite, BehindKey, body, BodyRigVariant.BehindState);
        SetArt(sprite, BodyKey, body, BodyRigVariant.BodyState);
        SetArt(sprite, FrontKey, body, BodyRigVariant.FrontState);
        ShowSlices(sprite, worn);

        foreach (var (key, warp) in worn.Warped)
        {
            if (!SetMap(sprite, worn, key, warp))
                worn.Warped.Remove(key);
        }

        PlaceAll(sprite, worn);
        foreach (var change in worn.Followers.Values)
        {
            change(posed);
        }
    }

    private bool SetArt(Entity<SpriteComponent?> sprite, string key, RSI rsi, string state)
    {
        if (!_sprite.LayerMapTryGet(sprite, key, out var index, false))
            return false;

        _sprite.LayerSetRsi(sprite, index, rsi, state);
        return true;
    }

    /// <summary>Lets go of a frame's art; it is made again when it is needed.</summary>
    private void DropPose(BodyRigPosed posed)
    {
        if (_baked.Remove(posed))
            _poseBytes -= posed.Bytes;

        Forget(posed.Body);
        Forget(posed.Maps);
        DropCloth(posed.Cloth);
        posed.Body = null;
        posed.Maps = null;
    }

    /// <summary>Lets go of the frame nobody wanted for longest. False when all were wanted a moment ago.</summary>
    private bool DropOldestPose()
    {
        BodyRigPosed? oldest = null;
        foreach (var posed in _baked)
        {
            if (oldest == null || posed.Wanted < oldest.Wanted)
                oldest = posed;
        }

        if (oldest == null || (_timing.RealTime - oldest.Wanted).TotalSeconds < PoseRest)
            return false;

        DropPose(oldest);
        return true;
    }

    /// <summary>Whether a frame's art is here, making it unless another was made since the screen was last drawn.</summary>
    private bool BakePose(BodyRigVariant variant, BodyRigPosed posed)
    {
        posed.Wanted = _timing.RealTime;
        if (posed.Body != null)
            return true;

        if (_bakedPose || _poseFull || posed.Failed || GetHuman() is not { } human)
            return false;

        if (_poseBytes >= MaxPoseBytes && !DropOldestPose())
        {
            _poseFull = true;
            return false;
        }

        _bakedPose = true;
        var baked = BodyRigBaker.Bake(variant.Rig, human, variant.Present, posed.Frame);
        if (LoadBaked(posed.Name, $"Frame {posed.Index} of custom body {variant.Key}", baked, posed.Cloth) is not { } art)
        {
            posed.Failed = true;
            return false;
        }

        (posed.Body, posed.Maps, posed.Bytes) = art;
        _baked.Add(posed);
        _poseBytes += posed.Bytes;
        return true;
    }
}

/// <summary>A body in one frame of an animation, as RSIs with the states of the standing body's.</summary>
public sealed class BodyRigPosed
{
    public string Name = "";
    public BodyRigTrigger Trigger;

    /// <summary>Which of the trigger's animations it is in.</summary>
    public int Number;

    /// <summary>Which of the animation's frames it is.</summary>
    public int Index;

    public BodyRigFrame Frame = default!;

    /// <summary>How far each part is from where it stands, by part and facing.</summary>
    public Vector2i[][] Moves = Array.Empty<Vector2i[]>();

    /// <summary>Per looping part, whether the frame changes it, so that its loops don't play.</summary>
    public List<bool> Changes = new();

    /// <summary>The composites and the clothing maps; null until the frame is first needed.</summary>
    public RSI? Body;

    public RSI? Maps;

    /// <summary>What is wrapped around the body's parts in it.</summary>
    public readonly BodyRigCloth Cloth = new();

    /// <summary>When it was last wanted, for dropping the least recently used.</summary>
    public TimeSpan Wanted;

    /// <summary>The size of its art.</summary>
    public long Bytes;

    /// <summary>Whether its art couldn't be loaded.</summary>
    public bool Failed;

    /// <summary>How long it shows, in seconds.</summary>
    public float Time => Frame.Time / 1000f;
}
