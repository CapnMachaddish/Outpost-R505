using Content.Shared._WG.Performance;
using Robust.Shared;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Performance;

/// <summary>Sends light sounds to the players in range of their source.</summary>
public sealed partial class WGLightSoundSystem : SharedWGLightSoundSystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>The sound prototypes use for no sound at all.</summary>
    private static readonly ResPath Silence = new("/Audio/_NF/Effects/silence.ogg");

    /// <summary>The eyes players see other z-levels through. Nothing on another level is heard.</summary>
    private const string ZLevelEye = "CEZLevelEye";

    private bool _enabled;
    private bool _pvs;
    private float _rangeSquared;

    private readonly List<(ICommonSession Session, MapCoordinates At)> _listeners = new();
    private GameTick _listenersAt;

    /// <summary>Sounds sent as messages this round; for tests and tuning.</summary>
    public int Sent { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGLightSoundCVars.Enabled, v => _enabled = v, true);
        Subs.CVar(_cfg, CVars.NetPVS, v => _pvs = v, true);
        // Twice the view range, as Filter.Pvs reaches.
        Subs.CVar(_cfg, CVars.NetMaxUpdateRange, v => _rangeSquared = v * v * 4f, true);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnAttached);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnDetached);
    }

    private void OnAttached(PlayerAttachedEvent ev) => _listenersAt = GameTick.Zero;

    private void OnDetached(PlayerDetachedEvent ev) => _listenersAt = GameTick.Zero;

    public override void PlayPredicted(SoundSpecifier? sound, EntityUid source, EntityUid? user, AudioParams? audioParams = null)
    {
        if (sound == null || IsSilent(sound))
            return;

        if (_enabled)
            Send(sound, source, user, audioParams);
        else
            _audio.PlayPredicted(sound, source, user, audioParams);
    }

    public override void PlayPvs(SoundSpecifier? sound, EntityUid source, AudioParams? audioParams = null)
    {
        if (sound == null || IsSilent(sound))
            return;

        if (_enabled)
            Send(sound, source, null, audioParams);
        else
            _audio.PlayPvs(sound, source, audioParams);
    }

    public override bool AnyoneNear(EntityUid source)
    {
        if (TerminatingOrDeleted(source))
            return false;

        if (!_pvs)
            return true;

        UpdateListeners();
        var at = _transform.GetMapCoordinates(source);
        foreach (var (_, spot) in _listeners)
        {
            if (InRange(at, spot))
                return true;
        }

        return false;
    }

    private static bool IsSilent(SoundSpecifier sound) => sound is SoundPathSpecifier path && path.Path == Silence;

    private void Send(SoundSpecifier sound, EntityUid source, EntityUid? user, AudioParams? audioParams)
    {
        if (TerminatingOrDeleted(source))
            return;

        var filter = Audience(source);
        if (user is { } predicts)
            filter.RemovePlayerByAttachedEntity(predicts);

        // Nobody in range hears it: nothing is made or sent.
        if (filter.Count == 0)
            return;

        var ev = new WGLightSoundEvent
        {
            Source = GetNetEntity(source),
            Sound = _audio.ResolveSound(sound),
            Params = audioParams ?? sound.Params,
        };

        RaiseNetworkEvent(ev, filter);
        Sent++;
    }

    /// <summary>The players who may hear a sound at an entity. Without PVS, that is everyone.</summary>
    private Filter Audience(EntityUid source)
    {
        var filter = Filter.Empty();
        if (!_pvs)
            return filter.AddAllPlayers(_player);

        UpdateListeners();
        var at = _transform.GetMapCoordinates(source);
        foreach (var (session, spot) in _listeners)
        {
            if (InRange(at, spot))
                filter.AddPlayer(session);
        }

        return filter;
    }

    private bool InRange(MapCoordinates source, MapCoordinates listener)
    {
        return source.MapId == listener.MapId
            && (source.Position - listener.Position).LengthSquared() < _rangeSquared;
    }

    /// <summary>
    /// Notes where every player hears from, once a tick: their body, what their eye follows (a vehicle, a camera) and
    /// the views they are subscribed to.
    /// </summary>
    private void UpdateListeners()
    {
        if (_listenersAt == _timing.CurTick)
            return;

        _listenersAt = _timing.CurTick;
        _listeners.Clear();
        foreach (var session in _player.NetworkedSessions)
        {
            if (session.AttachedEntity is not { } body)
                continue;

            AddListener(session, body);
            if (TryComp<EyeComponent>(body, out var eye) && eye.Target is { } target && target != body)
                AddListener(session, target);

            foreach (var view in session.ViewSubscriptions)
            {
                AddListener(session, view);
            }
        }
    }

    private void AddListener(ICommonSession session, EntityUid uid)
    {
        if (!TerminatingOrDeleted(uid) && Prototype(uid)?.ID != ZLevelEye)
            _listeners.Add((session, _transform.GetMapCoordinates(uid)));
    }
}
