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
// heard speaking, and nothing is sent for either; a pose for whoever the server says goes to one. BodyRigSystem.Flow.cs says which
// frame shows, and BodyRigSystem.Frames.cs makes them. Showing one only swaps the art of layers that are there already, so
// clothing isn't built again.
public sealed partial class BodyRigSystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    [Dependency] private IGameTiming _timing = default!;

    /// <summary>How long a doll waits before it plays a pose that ends again, in milliseconds.</summary>
    private const float Pause = 1000;

    /// <summary>A pose no body has, which leaves a doll standing.</summary>
    private const int NoPose = -1;

    /// <summary>How much slower or faster than at a human's run the frames may play.</summary>
    private const float SlowestPlay = 0.4f;

    private const float FastestPlay = 1.75f;

    /// <summary>
    /// The humanoids that show an animation whatever they do, as dolls: one frame, or all of them when it is null. Null
    /// for one that stands with nothing looping.
    /// </summary>
    private readonly Dictionary<EntityUid, (BodyRigTrigger Trigger, int Number, int? Frame)?> _shown = new();

    private bool _animate;

    private void InitializeMotion()
    {
        Subs.CVar(_cfg, BodyRigCVars.MaxFrames, frames => _animate = frames > 0, true);
        Subs.CVar(_cfg, BodyRigCVars.MaxLoops, loops => _loop = loops > 0, true);
    }

    /// <summary>Has a doll show one frame of an animation, or play all of them, until <see cref="Stand"/>.</summary>
    /// <param name="number">Which of the trigger's animations it is.</param>
    public void ShowFrames(EntityUid uid, BodyRigTrigger trigger, int? frame = null, int number = 0)
    {
        _walked.Remove(uid);
        var shown = (trigger, number, frame);
        if (_shown.TryGetValue(uid, out var before) && before == shown)
            return;

        _shown[uid] = shown;
        if (!_worn.TryGetValue(uid, out var worn))
            return;

        // From one pose it goes on to the next, as its wearer would.
        if (before is not { Trigger: BodyRigTrigger.Pose, Frame: null } || shown is not { trigger: BodyRigTrigger.Pose, frame: null } || number == NoPose)
            worn.Flow = new Flow();

        foreach (var loop in worn.Loops)
        {
            loop.Time = Stopped;
        }
    }

    /// <summary>Has a doll stand from now on, with its loops playing as those of somebody who stands do.</summary>
    public void Idle(EntityUid uid)
    {
        ShowFrames(uid, BodyRigTrigger.Pose, null, NoPose);
    }

    /// <summary>Has a doll stand from now on, with nothing looping.</summary>
    public void Stand(EntityUid uid)
    {
        _walked.Remove(uid);
        _shown[uid] = null;
        if (_worn.TryGetValue(uid, out var worn))
            worn.Flow = new Flow();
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
        // One without any animation goes somewhere all the same.
        var walk = _walked.GetValueOrDefault(uid);
        var (tiles, time) = walk != null ? Take(walk) : default;
        if (worn.Variant.Poses.Count == 0)
            return;

        var wanted = walk != null ? WalkDoll(uid, worn, walk, tiles, time) : Wanted(uid, worn, frameTime);
        if (wanted != worn.Posed)
            Pose(uid, worn, wanted);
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

        ShowMaps(sprite, worn);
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
}

/// <summary>A body in one frame of an animation, as RSIs with the states of the standing body's.</summary>
public sealed class BodyRigPosed
{
    public string Name = "";

    /// <summary>The body it is a frame of.</summary>
    public BodyRigVariant Variant = default!;

    public BodyRigTrigger Trigger;

    /// <summary>Which of the trigger's animations it is in, as <see cref="BodyRigData.Animation"/> counts them.</summary>
    public int Number;

    /// <summary>Which of the animation's frames it is.</summary>
    public int Index;

    public BodyRigFrame Frame = default!;

    /// <summary>How far each part is from where it stands, by part and facing.</summary>
    public Vector2i[][] Moves = Array.Empty<Vector2i[]>();

    /// <summary>Per looping part, whether the frame changes it, so that its loops don't play.</summary>
    public List<bool> Changes = new();

    /// <summary>The composites; null until the frame is made.</summary>
    public RSI? Body;

    /// <summary>The clothing maps of <see cref="Drawn"/>, but for those that garments are drawn out without.</summary>
    public RSI? Maps;

    /// <summary>What of it was made: the maps of a slot only once something is worn there.</summary>
    public BodyRigDrawn Drawn;

    /// <summary>
    /// Whether it was whole once, so that it may be shown. What is put on after that is seen on it as soon as its map is made,
    /// and the body goes on moving meanwhile.
    /// </summary>
    public bool Here;

    /// <summary>What is wrapped around the body's parts in it.</summary>
    public readonly BodyRigCloth Cloth = new();

    /// <summary>When it was last wanted, for dropping the least recently used.</summary>
    public TimeSpan Wanted;

    /// <summary>When it was last to be made ahead of its time, as a number of times the screen was drawn, how much that matters and its place in that order.</summary>
    public long Foreseen;

    public int Rank;

    public int Order;

    /// <summary>What it is being made by, if it is. Whatever else is made for it is out of date.</summary>
    public object? Job;

    /// <summary>The size of its art.</summary>
    public long Bytes;

    /// <summary>Whether its art couldn't be made.</summary>
    public bool Failed;

    /// <summary>How long it shows, in seconds.</summary>
    public float Time => Frame.Time / 1000f;
}
