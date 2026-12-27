using System.Linq;
using System.Numerics;
using Content.Client.Power.EntitySystems;
using Content.Shared._WG.ShipBody;
using Content.Shared.Camera;
using Content.Shared.CCVar;
using Content.Shared.Doors.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.ShipBody;

/// <summary>
/// Plays what a ship does with its body on the parts this client can see. Breath lies lowest, the ship's mood over it, and gestures on top,
/// the newest last. .Parts writes lamps, glows, door leaves and plumes and puts each back as it was; .Sounds makes the noise.
/// </summary>
public sealed partial class WGShipBodyPlayerSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedCameraRecoilSystem _recoil = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>The most lamps of one ship this client moves, nearest to the view first, and the most of its doors.</summary>
    private const int MostLamps = 64;
    private const int MostDoors = 30;

    /// <summary>Seconds between two looks for the parts of ships, and until a ship nothing asks about is forgotten.</summary>
    private const float PartsAge = 1f;
    private const float PartsKept = 5f;

    /// <summary>How far from the view a hull can be, in tiles, to breathe or show its mood.</summary>
    private const float NearView = 20f;

    /// <summary>How far a breath dims the lamps.</summary>
    private const float BreathDepth = 0.03f;

    /// <summary>Seconds a leading light waits on each lamp when there is nobody to wait for.</summary>
    private const float AheadPace = 0.6f;
    private const float AheadReach = 2.2f;

    private readonly List<WGShipPlay> _plays = new();

    /// <summary>The mood of each ship as it plays here, or null for one this player doesn't want to see.</summary>
    private readonly Dictionary<EntityUid, WGShipPlay?> _moods = new();
    private readonly Dictionary<EntityUid, ShipParts> _parts = new();
    private readonly List<EntityUid> _stale = new();

    // Scratch for one track.
    private readonly List<WGShipPart> _taking = new();
    private readonly HashSet<EntityUid> _quiet = new();

    private WGShipGestureView _view;
    private WGShipReflexView _reflexView;

    /// <summary>Seconds this client has played for, so nothing here goes by the wall clock.</summary>
    private double _clock;

    /// <summary>Moods that were told of already, by when each began.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _told = new();

    private bool _still;
    private float _volume = 1f;

    /// <summary>Gestures playing now. Tests read it.</summary>
    public IReadOnlyList<WGShipPlay> Plays => _plays;

    /// <summary>Raised for each gesture this client is told of, for the line in chat.</summary>
    public event Action<WGShipGestureEvent, WGShipGesturePrototype>? Started;

    /// <summary>What this client has found on one ship.</summary>
    private sealed class ShipParts
    {
        public readonly List<WGShipPart> Lamps = new();
        public readonly List<WGShipPart> Doors = new();
        public readonly List<WGShipPart> Thrusters = new();

        /// <summary>Seconds since something last asked for them.</summary>
        public float Unasked;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGShipGestureEvent>(OnGesture);
        SubscribeNetworkEvent<WGShipGestureStopEvent>(OnStop);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => Clear());
        Subs.CVar(_cfg, WGShipBodyCVars.View, value => { _view = (WGShipGestureView) value; StartOver(); }, true);
        Subs.CVar(_cfg, WGShipBodyCVars.ReflexView, value => { _reflexView = (WGShipReflexView) value; StartOver(); }, true);
        Subs.CVar(_cfg, WGShipBodyCVars.Volume, value => _volume = value, true);
        Subs.CVar(_cfg, CCVars.ReducedMotion, value => { _still = value; StartOver(); }, true);
    }

    /// <summary>
    /// Ends what plays, as it was set up for the player's old settings. Moods are set up anew, and every part finds its way back by itself.
    /// </summary>
    private void StartOver()
    {
        _plays.Clear();
        _moods.Clear();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        Clear();
    }

    /// <summary>Ends everything at once and gives every part back.</summary>
    public void Clear()
    {
        _plays.Clear();
        _moods.Clear();
        _parts.Clear();
        _told.Clear();
        ReleaseAll();
    }

    private void OnStop(WGShipGestureStopEvent msg)
    {
        _plays.RemoveAll(play => play.Message.Id == msg.Id);
    }

    private void OnGesture(WGShipGestureEvent msg)
    {
        if (!_prototype.TryIndex(msg.Gesture, out var gesture))
            return;

        Started?.Invoke(msg, gesture);
        if (!TryGetEntity(msg.Ship, out var ship) || MakePlay(msg, gesture, ship.Value) is not { } play)
            return;

        // Only a few at once are worth playing. The newest wins the lamps anyway.
        if (_plays.Count >= 12)
            _plays.RemoveAt(0);

        _plays.Add(play);
    }

    /// <summary>Sets a gesture up as this player wants to see it, or null if they don't.</summary>
    private WGShipPlay? MakePlay(WGShipGestureEvent msg, WGShipGesturePrototype gesture, EntityUid ship)
    {
        if (gesture.Reflex ? _reflexView == WGShipReflexView.Off : _view is WGShipGestureView.WordsOnly or WGShipGestureView.Off)
            return null;

        var quiet = gesture.Reflex && _reflexView == WGShipReflexView.Quiet;
        var play = new WGShipPlay
        {
            Message = msg,
            Gesture = gesture,
            Ship = ship,
            Slow = _still || _view == WGShipGestureView.SlowFades,
            Silent = quiet,
            Depth = msg.Depth * (quiet ? 0.5f : 1f),
            Sounded = new int[gesture.Tracks.Count],
        };

        var span = TryComp<MapGridComponent>(ship, out var grid) ? Furthest(grid.LocalAABB, msg.Place) : 0f;
        foreach (var track in gesture.Tracks)
        {
            var steps = track.Order switch
            {
                WGGestureOrder.Turns => msg.Lamps?.Count ?? MostLamps,
                WGGestureOrder.Outward or WGGestureOrder.Inward => gesture.Reach == WGGestureReach.Ship ? span : 10f,
                _ => 0f,
            };
            play.LongestWait = MathF.Max(play.LongestWait, steps * track.Step);
        }

        if (gesture.KnockBack && msg.Beats is { Count: > 0 } beats)
            play.LongestWait = MathF.Max(play.LongestWait, beats[^1]);

        if (msg.Lead == WGGesturePart.Hull)
        {
            play.HullBeats = gesture.Tracks.Where(track => track.Part == WGGesturePart.Lamps)
                .SelectMany(track => WGGestureScore.Beats(track))
                .Distinct()
                .OrderBy(beat => beat)
                .ToList();
        }

        return play;
    }

    /// <summary>How far the furthest corner of a hull is from a place aboard.</summary>
    private static float Furthest(Box2 hull, Vector2 place)
    {
        var x = MathF.Max(MathF.Abs(hull.Left - place.X), MathF.Abs(hull.Right - place.X));
        var y = MathF.Max(MathF.Abs(hull.Bottom - place.Y), MathF.Abs(hull.Top - place.Y));
        return MathF.Sqrt(x * x + y * y);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _clock += frameTime;
        BeginFrame();
        LookForParts();
        _under = true;
        PlayBodies(frameTime);
        _under = false;

        for (var i = _plays.Count - 1; i >= 0; i--)
        {
            var play = _plays[i];
            play.Age += frameTime;
            if (play.Over || TerminatingOrDeleted(play.Ship) || !play.Gesture.Mindless && IsMindless(play.Ship))
                _plays.RemoveAt(i);
        }

        foreach (var play in _plays)
        {
            Play(play);
        }

        EndFrame(frameTime);
    }

    /// <summary>Whether a ship's mind is known to be gone, by its core's power or its own going.</summary>
    private bool IsMindless(EntityUid ship) => TryComp<WGShipBodyComponent>(ship, out var body) && !body.Awake;

    /// <summary>Plays the breath and the mood of every ship in view that has a mind.</summary>
    private void PlayBodies(float frameTime)
    {
        _stale.Clear();
        foreach (var (ship, parts) in _parts)
        {
            parts.Unasked += frameTime;
            if (TerminatingOrDeleted(ship) || parts.Unasked > PartsKept)
                _stale.Add(ship);
        }

        foreach (var ship in _moods.Keys)
        {
            if (!TryComp<WGShipBodyComponent>(ship, out var body) || !body.Awake || body.Mood == null)
                _stale.Add(ship);
        }

        foreach (var ship in _stale)
        {
            if (!TryComp<WGShipBodyComponent>(ship, out var body) || !body.Awake || body.Mood == null)
                _moods.Remove(ship);
            if (_parts.TryGetValue(ship, out var parts) && (TerminatingOrDeleted(ship) || parts.Unasked > PartsKept))
                _parts.Remove(ship);
            if (TerminatingOrDeleted(ship))
                _told.Remove(ship);
        }

        var query = EntityQueryEnumerator<WGShipBodyComponent, TransformComponent>();
        while (query.MoveNext(out var ship, out var body, out var xform))
        {
            if (!body.Awake || xform.MapID != _eye.CurrentEye.Position.MapId || !IsNearView(ship))
                continue;

            if (body.Breath > 0f && body.Reflexes && _reflexView != WGShipReflexView.Off && !_still)
                Breathe(ship, body);

            if (body.Mood is { } mood)
                PlayMood(ship, body, mood);
        }
    }

    private bool IsNearView(EntityUid ship)
    {
        return TryComp<MapGridComponent>(ship, out var grid)
               && grid.LocalAABB.Enlarged(NearView).Contains(Vector2.Transform(_eye.CurrentEye.Position.Position, _transform.GetInvWorldMatrix(ship)));
    }

    private void Breathe(EntityUid ship, WGShipBodyComponent body)
    {
        var turn = _timing.CurTime.TotalSeconds % body.Breath / body.Breath;
        var depth = _reflexView == WGShipReflexView.Quiet ? BreathDepth / 2f : BreathDepth;
        var level = 1f - depth * (0.5f - 0.5f * MathF.Cos((float) turn * MathF.Tau));
        SetQuiet(ship, false);
        foreach (var lamp in Parts(ship).Lamps)
        {
            if (!_quiet.Contains(lamp.Uid))
                WantLamp(lamp.Uid, new WGShipWant { Level = level });
        }
    }

    /// <summary>Plays the mood a ship is in from when it began, so someone who comes aboard later finds it as it is.</summary>
    private void PlayMood(EntityUid ship, WGShipBodyComponent body, ProtoId<WGShipGesturePrototype> id)
    {
        var age = MathF.Max(0f, (float) (_timing.CurTime - body.MoodStart).TotalSeconds);
        if (!_moods.TryGetValue(ship, out var play) || _told.GetValueOrDefault(ship) != body.MoodStart)
        {
            if (!_prototype.TryIndex(id, out var gesture))
                return;

            var msg = new WGShipGestureEvent { Gesture = id, Ship = GetNetEntity(ship), Place = body.MoodPlace };

            // Said once, by those who were there when it began.
            if (age < 3f && _told.GetValueOrDefault(ship) != body.MoodStart)
                Started?.Invoke(msg, gesture);

            _told[ship] = body.MoodStart;

            _moods[ship] = play = MakePlay(msg, gesture, ship);
        }

        if (play == null)
            return;

        play.Age = age;
        Play(play);
    }

    private void Play(WGShipPlay play)
    {
        SetQuiet(play.Ship, play.Gesture.Warning);
        if (play.Gesture.Tracks.Exists(track => track.Pick == WGGesturePick.Ahead))
            MoveAhead(play);

        for (var i = 0; i < play.Gesture.Tracks.Count; i++)
        {
            var track = play.Gesture.Tracks[i];
            switch (track.Part)
            {
                case WGGesturePart.Voice:
                    PlayVoice(play, track, i);
                    break;
                case WGGesturePart.Shove:
                    Shove(play, track, i);
                    break;
                case WGGesturePart.Target:
                    PlayTarget(play, track);
                    break;
                default:
                    PlayTrack(play, track);
                    break;
            }
        }

        PlayHull(play);
    }

    private void PlayTarget(WGShipPlay play, WGGestureTrack track)
    {
        if (!TryGetEntity(play.Message.Target, out var target) || TerminatingOrDeleted(target.Value))
            return;

        var level = Sample(play, track, play.Age) * play.Depth;
        WantGlow(target.Value, new WGShipWant { Level = level, Color = track.Color ?? Color.White, Lean = 1f, Slow = play.Slow });
    }

    private void PlayTrack(WGShipPlay play, WGGestureTrack track)
    {
        // A quiet or slow show moves lamps and glows only.
        var moves = track.Part is WGGesturePart.Leaves or WGGesturePart.Shiver or WGGesturePart.Plumes;
        if (moves && (play.Slow || play.Silent))
            return;

        var part = track.Part == WGGesturePart.Lamps ? Lead(play) : track.Part;
        if (part == WGGesturePart.Hull)
            return;

        Take(play, track, part);
        if (_taking.Count == 0)
            return;

        var hull = CompOrNull<MapGridComponent>(play.Ship)?.LocalAABB ?? default;
        var furthest = track.Order == WGGestureOrder.Inward ? Furthest(hull, play.Message.Place) : 0f;
        for (var i = 0; i < _taking.Count; i++)
        {
            var (uid, position) = _taking[i];
            var wait = track.Step * track.Order switch
            {
                WGGestureOrder.Turns => i,
                WGGestureOrder.Outward => Vector2.Distance(position, play.Message.Place),
                WGGestureOrder.Inward => MathF.Max(0f, furthest - Vector2.Distance(position, play.Message.Place)),
                _ => 0f,
            };
            var age = play.Age - wait;
            var rest = WGGestureScore.Rest(track.Part);
            var level = rest + (Sample(play, track, age) - rest) * play.Depth;
            var want = new WGShipWant
            {
                Level = level,
                Color = track.Color ?? Color.White,
                Lean = WGGestureScore.ColorAt(track, age),
                Slow = play.Slow,
                By = play.Message.Id,
            };
            switch (part)
            {
                case WGGesturePart.Lamps:
                    // A single lamp plays both sides: the lower of the two, so that a no is one long dip.
                    if (_taking.Count == 1 && track.Pick is WGGesturePick.Left or WGGesturePick.Right
                        && _lampsOver.TryGetValue(uid, out var other) && other.By == want.By)
                        want.Level = MathF.Min(want.Level, other.Level);

                    // At rest it leaves the lamp to what lies under it.
                    if (want.Level != 1f || want.Lean > 0f)
                        WantLamp(uid, want);
                    break;
                case WGGesturePart.Doors:
                case WGGesturePart.Screens:
                    if (track.Part == WGGesturePart.Lamps)
                        want.Level = WGGestureScore.StandIn(level);
                    want.Lean = 1f;
                    if (want.Level > 0f && HasLight(uid, part))
                        WantGlow(uid, want);
                    break;
                case WGGesturePart.Leaves:
                case WGGesturePart.Shiver:
                    if (level != 0f)
                        WantLeaf(uid, level, part == WGGesturePart.Shiver);
                    break;
                case WGGesturePart.Plumes:
                    if (level != 0f)
                        WantPlume(uid, level);
                    break;
            }
        }
    }

    private static float Sample(WGShipPlay play, WGGestureTrack track, float age)
    {
        var rest = WGGestureScore.Rest(track.Part);
        return play.Slow ? WGGestureScore.SampleSlow(track, age, rest) : WGGestureScore.Sample(track, age, rest);
    }

    /// <summary>What plays the lamps' part for this client. A mood has no message, and stays with the lamps.</summary>
    private static WGGesturePart Lead(WGShipPlay play) => play.Gesture.Mood ? WGGesturePart.Lamps : play.Message.Lead;

    /// <summary>Whether a door or a console has power for a light.</summary>
    private bool HasLight(EntityUid uid, WGGesturePart part)
    {
        return (part != WGGesturePart.Doors || HasComp<AirlockComponent>(uid)) && _power.IsPowered(uid);
    }

    /// <summary>Notes what is shushed on a ship, unless this is a warning.</summary>
    private void SetQuiet(EntityUid ship, bool warning)
    {
        _quiet.Clear();
        if (warning || !TryComp<WGShipBodyComponent>(ship, out var body))
            return;

        foreach (var net in body.Quiet)
        {
            if (TryGetEntity(net, out var uid))
                _quiet.Add(uid.Value);
        }
    }

    /// <summary>Fills in which parts take a track now.</summary>
    private void Take(WGShipPlay play, WGGestureTrack track, WGGesturePart part)
    {
        Gather(play, part);

        // The one ahead is counted along the whole way, seen or not, so it is picked by name.
        if (track.Pick == WGGesturePick.Ahead)
        {
            EntityUid? ahead = null;
            if (play.Message.Lamps is { } way && play.Ahead < way.Count && TryGetEntity(way[play.Ahead], out var next))
                ahead = next;

            _taking.RemoveAll(taker => taker.Uid != ahead);
        }

        Choose(play, track, part);
    }

    /// <summary>Lists the parts of one kind that are in a gesture and in view, without the shushed ones.</summary>
    private void Gather(WGShipPlay play, WGGesturePart part)
    {
        _taking.Clear();
        var named = part switch
        {
            WGGesturePart.Lamps => play.Message.Lamps,
            WGGesturePart.Screens => play.Message.Screens,
            WGGesturePart.Plumes => null,
            WGGesturePart.Leaves or WGGesturePart.Shiver when play.Gesture.Reach == WGGestureReach.Ship => null,
            _ => play.Message.Doors,
        };
        if (named != null)
        {
            foreach (var net in named)
            {
                if (TryGetEntity(net, out var uid) && InView(uid.Value))
                    _taking.Add(new WGShipPart(uid.Value, Place(uid.Value, play.Ship)));
            }
        }
        else
        {
            var parts = Parts(play.Ship);
            _taking.AddRange(part switch
            {
                WGGesturePart.Lamps => parts.Lamps,
                WGGesturePart.Plumes => parts.Thrusters,
                WGGesturePart.Screens => new List<WGShipPart>(),
                _ => parts.Doors,
            });
        }

        _taking.RemoveAll(taker => _quiet.Contains(taker.Uid));
    }

    private void Choose(WGShipPlay play, WGGestureTrack track, WGGesturePart part)
    {
        if (_taking.Count == 0)
            return;

        var place = About(play);
        if (track.Radius > 0f)
            _taking.RemoveAll(taker => Vector2.Distance(taker.Position, place) > track.Radius);

        switch (track.Pick)
        {
            case WGGesturePick.Nearest:
            case WGGesturePick.Others:
                if (_taking.Count == 0)
                    return;

                var nearest = _taking.MinBy(taker => Vector2.DistanceSquared(taker.Position, place)).Uid;
                var only = track.Pick == WGGesturePick.Nearest;
                _taking.RemoveAll(taker => taker.Uid == nearest != only);
                break;
            case WGGesturePick.Left:
            case WGGesturePick.Right:
                // A single one has no sides, so it does both parts and says one long no.
                if (_taking.Count == 1 && part != WGGesturePart.Plumes)
                    return;

                var left = track.Pick == WGGesturePick.Left;
                if (part == WGGesturePart.Plumes)
                {
                    var middle = CompOrNull<MapGridComponent>(play.Ship)?.LocalAABB.Center.X ?? 0f;
                    _taking.RemoveAll(taker => taker.Position.X < middle != left);
                    break;
                }

                var least = _taking[0].Position;
                var most = least;
                foreach (var taker in _taking)
                {
                    least = Vector2.Min(least, taker.Position);
                    most = Vector2.Max(most, taker.Position);
                }

                _taking.RemoveAll(taker => WGGestureScore.IsLeft(taker.Position, least, most) != left);
                break;
            case WGGesturePick.HitSide:
                _taking.RemoveAll(taker => Vector2.Dot(taker.Position - play.Message.Place, play.Message.Side) < 0f);
                break;
        }
    }

    /// <summary>Where a gesture's person is now, as this client sees them, or else its place.</summary>
    private Vector2 About(WGShipPlay play)
    {
        return play.Gesture.Target == WGGestureTarget.Person ? PersonPlace(play) ?? play.Message.Place : play.Message.Place;
    }

    private Vector2? PersonPlace(WGShipPlay play)
    {
        return TryGetEntity(play.Message.Person, out var person) && !TerminatingOrDeleted(person.Value) && InView(person.Value)
               && Transform(person.Value).GridUid == play.Ship
            ? Place(person.Value, play.Ship)
            : null;
    }

    /// <summary>Moves a leading light on past every lamp its person has reached. Each client goes by where it sees them.</summary>
    private void MoveAhead(WGShipPlay play)
    {
        if (play.Message.Lamps is not { Count: > 0 } way || play.Ahead >= way.Count)
        {
            // It got there. What is left is the target, for a moment.
            play.Age = MathF.Max(play.Age, play.Gesture.Length - 1.5f);
            return;
        }

        if (play.Message.Person == null)
        {
            if (play.Age - play.AheadSince >= AheadPace)
            {
                play.Ahead++;
                play.AheadSince = play.Age;
            }

            return;
        }

        if (PersonPlace(play) is not { } person)
            return;

        for (var i = way.Count - 1; i >= play.Ahead; i--)
        {
            if (!TryGetEntity(way[i], out var lamp) || !InView(lamp.Value) || Vector2.Distance(Place(lamp.Value, play.Ship), person) > AheadReach)
                continue;

            play.Ahead = i + 1;
            return;
        }
    }

    /// <summary>Whether this client has an entity and it hasn't left its view.</summary>
    private bool InView(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && (MetaData(uid).Flags & MetaDataFlags.Detached) == 0;
    }

    /// <summary>Where something is in a ship's own coordinates, also when it is on another ship.</summary>
    private Vector2 Place(EntityUid uid, EntityUid ship)
    {
        var xform = Transform(uid);
        return xform.ParentUid == ship
            ? xform.LocalPosition
            : Vector2.Transform(_transform.GetWorldPosition(xform), _transform.GetInvWorldMatrix(ship));
    }
}
