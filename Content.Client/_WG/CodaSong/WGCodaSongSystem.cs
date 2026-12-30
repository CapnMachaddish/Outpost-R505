using System.Linq;
using System.Numerics;
using Content.Client._WG.Audio;
using Content.Client.Audio;
using Content.Shared._WG.CodaSong;
using Content.Shared._WG.Lattice;
using Content.Shared.CCVar;
using Content.Shared.Ghost;
using Content.Shared.Damage;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Client.Audio;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.CodaSong;

/// <summary>The song the Coda sings in a drifting mind: every part of a piece at once, mixed live from the listener's Drift and state.</summary>
public sealed partial class WGCodaSongSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ContentAudioSystem _music = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private WGAudioPreloadSystem _preload = default!;

    /// <summary>The order voices come in as the pull grows: the soprano first, the profondo last.</summary>
    private static readonly string[] Order = { "soprano", "alto", "tenor", "bass", "profondo" };

    /// <summary>Each piece swells in over this long from its start, and away over this long before its end.</summary>
    private const float PieceFade = 5f;

    /// <summary>Below this pull nothing sings.</summary>
    private const float Threshold = 0.08f;

    private const float Silent = -80f;

    /// <summary>One file of a piece: decoded once its voice is about to be heard, and freed with the piece.</summary>
    private sealed class Stem
    {
        public readonly ResPath Path;
        public WGAudioLoad? Load;
        public EntityUid? Player;

        /// <summary>Seconds since its voice last needed it.</summary>
        public float Quiet;

        public Stem(ResPath path)
        {
            Path = path;
        }
    }

    private sealed class Voice
    {
        public readonly Stem Clean;
        public readonly Stem? Turned;
        public float Gain;
        public float TurnedGain;

        public Voice(Stem clean, Stem? turned)
        {
            Clean = clean;
            Turned = turned;
        }
    }

    /// <summary>How long before a piece is due it is picked, so its first stems are decoded by then.</summary>
    private static readonly TimeSpan PrepareAhead = TimeSpan.FromSeconds(8);

    /// <summary>How long a picked piece is kept once nothing pulls, so hovering at the edge doesn't decode one after another.</summary>
    private static readonly TimeSpan KeepUpcoming = TimeSpan.FromSeconds(30);

    /// <summary>How long a picked piece has to have stopped fitting before another is picked, for a listener on the line between two.</summary>
    private static readonly TimeSpan KeepMisfit = TimeSpan.FromSeconds(2);

    /// <summary>How long to wait before looking again when no piece fits the listener.</summary>
    private static readonly TimeSpan RetryPick = TimeSpan.FromSeconds(1);

    /// <summary>Seconds a stem can go unheard before its memory is given back; it rejoins in step if it is needed again.</summary>
    private const float KeepQuiet = 15f;

    private WGCodaSongPrototype? _song;
    private WGCodaSongPrototype? _upcoming;
    private ResPath? _lastSong;
    private Dictionary<string, Voice> _voices = new();
    private Dictionary<string, Voice> _upcomingVoices = new();
    private readonly List<Stem> _stems = new();
    private readonly List<AudioComponent> _joining = new();
    private TimeSpan _upcomingUntil;
    private TimeSpan _upcomingFitted;
    private readonly List<(Vector2 Position, float Strength)> _anchors = new();
    private TimeSpan _started;
    private TimeSpan _next;
    private TimeSpan _nextPick;
    private float _fade;
    private float _musicVolume = 1f;
    private bool _holding;
    private TimeSpan? _pauseAt;
    private bool _cutShort;

    /// <summary>How long the song and an ambient track take to cross over, either way.</summary>
    private const float HandOver = 4f;
    private float _disturbedFor;
    private float _disturbance;
    private TimeSpan _bracedUntil;

    /// <summary>Whether nothing of the song can be heard: ambient music is all the way down, or something else holds the music.</summary>
    private bool Muted => _musicVolume <= 0f || _music.WgMusicHeldElsewhere;

    /// <summary>Whether a voice that is due to turn is waiting for its turned stem.</summary>
    private bool _turnWaiting;

    /// <summary>The stems playing now, heard or not yet.</summary>
    public IEnumerable<ResPath> PlayingStems => _stems.Where(s => s.Player != null).Select(s => s.Path);

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, CCVars.AmbientMusicVolume, v => _musicVolume = v, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        StopSong();
        DropUpcoming();
    }

    /// <summary>Turns every singer for a moment, as when a wave of warped space passes through the listener.</summary>
    public void Disturb(float seconds, float amount)
    {
        _disturbedFor = MathF.Max(_disturbedFor, seconds);
        _disturbance = MathF.Max(_disturbance, amount);
    }

    /// <summary>Has the turned side of every voice being heard ready, for as long as this is called: something near may disturb them.</summary>
    public void Brace()
    {
        _bracedUntil = _timing.CurTime + TimeSpan.FromSeconds(2);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var now = _timing.CurTime;
        var (pull, turn, source, drift) = Listen();

        // The moment only runs once the turned stems it needs are there to be heard.
        if (_disturbedFor > 0f && !_turnWaiting)
            _disturbedFor -= frameTime;

        // The song outranks every ambient track, a Lattice band's own piece included; a heart's outranks combat too.
        var heart = source != null;

        // Reaching the top of the scale mid-piece: that piece ebbs away now, and the finality follows soon after.
        if (_song is { Source: null } && !_cutShort && drift >= 90f && _song.MinDrift < 85f)
            CutShort(now);

        // A heart coming into reach, another taking over, or the listener leaving one: the piece playing ebbs away and
        // the one that fits follows soon after.
        if (_song != null && !_cutShort && _song.Source != source)
            CutShort(now);

        if (_song != null && now >= _started + TimeSpan.FromSeconds(_song.Length))
        {
            var quick = _cutShort;
            StopSong();
            _next = now + TimeSpan.FromSeconds(quick ? _random.NextFloat(1f, 3f)
                : _random.NextFloat(heart ? 6f : 20f, heart ? 15f : 60f));
        }

        // While the song has the listener, between its pieces too, music is faded out and then held off. Combat music
        // is blended with instead, unless a heart is singing. Once the song has faded away, the music fades back in.
        var want = (pull >= Threshold || _song != null) && (heart || !_music.WgCombatMusicPlaying);
        if (want && !_holding)
        {
            _holding = true;
            _music.WgCodaSongHolding = true;
            _music.FadeOutMusicWolfgate(HandOver);
            _pauseAt = now + TimeSpan.FromSeconds(HandOver - 0.1);
        }
        else if (!want && _holding && _pauseAt == null)
        {
            // Not while the music is still fading out to it: that fade would run on and stop the track. Once it is
            // held, it can be given back.
            Release();
        }

        if (_holding && _pauseAt is { } pauseAt && now >= pauseAt)
        {
            _pauseAt = null;
            _music.PauseMusicWolfgate(WgMusicPauseReason.CodaSong);
        }
        else if (_holding && _pauseAt == null)
        {
            // The playlist starts its next track on its own; hold every new one paused too.
            _music.EnforceMusicPauseWolfgate();
        }

        // Fade in while something pulls; fade out and stop once nothing does.
        _fade = Math.Clamp(_fade + (pull >= Threshold ? frameTime / 3f : -frameTime / HandOver), 0f, 1f);
        if (_song == null && pull < Threshold)
        {
            if (_upcoming != null && now >= _upcomingUntil)
                DropUpcoming();
            return;
        }

        if (_song != null && _fade <= 0f)
        {
            StopSong();
            return;
        }

        if (_disturbedFor > 0f)
            turn = MathF.Max(turn, _disturbance);
        else
            _disturbance = 0f;

        // Near death the choir goes wrong; in crisis every voice but one falls away, and that one sings clear.
        var (danger, crisis) = Danger();
        if (crisis)
            turn = 0f;
        else
            turn = MathF.Max(turn, danger * 0.9f);

        if (_song == null)
            Prepare(now, source, pull, turn, drift, crisis);
        else
            Mix(pull, turn, drift, frameTime, danger, crisis, heart);
    }

    /// <summary>Brings the piece playing to its closing fade now, from wherever its fade stands, without a jump.</summary>
    private void CutShort(TimeSpan now)
    {
        if (_song == null)
            return;

        _cutShort = true;
        var elapsed = (float) (now - _started).TotalSeconds;
        var remaining = MathF.Min(PieceFade, MathF.Min(elapsed, _song.Length - elapsed));
        var cut = now - TimeSpan.FromSeconds(_song.Length - MathF.Max(0f, remaining));
        // Earlier than it began: the further back its start is put, the nearer its end it stands.
        if (cut < _started)
            _started = cut;
    }

    /// <summary>Lets the music go: it fades back in where it was held, or starts again on its own.</summary>
    private void Release()
    {
        if (!_holding)
            return;

        _holding = false;
        _pauseAt = null;
        _music.WgCodaSongHolding = false;
        _music.ResumeMusicFadingWolfgate(WgMusicPauseReason.CodaSong, HandOver);
    }

    /// <summary>How close the listener is to falling, 0 to 1, and whether they already have.</summary>
    private (float Danger, bool Crisis) Danger()
    {
        if (_player.LocalEntity is not { } me || !TryComp<MobStateComponent>(me, out var state))
            return (0f, false);

        if (state.CurrentState == MobState.Critical)
            return (1f, true);

        if (state.CurrentState != MobState.Alive || !TryComp<DamageableComponent>(me, out var damage)
            || !_thresholds.TryGetIncapThreshold(me, out var incap) || incap.Value <= 0)
            return (0f, false);

        return (Math.Clamp(damage.TotalDamage.Float() / incap.Value.Float(), 0f, 1f), false);
    }

    /// <summary>How hard the song pulls at the listener, how far its singers have turned, and why.</summary>
    private (float Pull, float Turn, string? Source, float Drift) Listen()
    {
        if (_player.LocalEntity is not { } me)
            return (0f, 0f, null, 0f);

        // The dead in the Coda have joined the choir: every voice, clear and close, from any piece.
        if (HasComp<GhostComponent>(me) && InCoda(me))
            return (1f, 0f, null, -1f);

        // The client only sees Drift in steps: the band's, and what the listener carries in their head.
        var drift = TryComp<WGDriftComponent>(me, out var mind) ? Math.Max(Math.Max(mind.Level, mind.MindLevel), mind.FeltLevel) * WGDriftComponent.LevelStep : 0f;
        var pull = Math.Clamp((drift - 8f) / 70f, 0f, 1f);
        // The middle of the scale turns the singers one by one; past 90 they come back, clear.
        var turn = drift >= 90f ? 0f : Math.Clamp((drift - 55f) / 30f, 0f, 1f);
        string? source = null;

        // A heart in reach, as the server reports it: it takes the listener over, near or far.
        if (TryComp<WGSongListenerComponent>(me, out var listener) && listener.Source != null)
        {
            pull = MathF.Max(pull, listener.Near);
            source = listener.Source;
            turn = MathF.Max(turn, listener.Turned);
        }

        return (pull, turn, source, drift);
    }

    /// <summary>Whether an entity is in the Coda's hazard bands, worked out from its map's Lattice field.</summary>
    private bool InCoda(EntityUid uid)
    {
        if (Transform(uid).MapUid is not { } map || !TryComp<WGLatticeFieldComponent>(map, out var field)
            || !_proto.TryIndex(field.Profile, out var profile) || field.Thresholds.Count == 0)
            return false;

        _anchors.Clear();
        for (var i = 0; i < field.Anchors.Count && i < field.Strengths.Count; i++)
        {
            _anchors.Add((field.Anchors[i], field.Strengths[i]));
        }

        var strength = WGLatticeMath.Field(_transform.GetWorldPosition(uid), _anchors, profile.Reach);
        return WGLatticeMath.Band(strength, field.Thresholds) >= profile.HazardBand;
    }

    /// <summary>Picks the next piece ahead of time and has the stems it opens with decoded, then starts it once it is due and they are ready.</summary>
    private void Prepare(TimeSpan now, string? source, float pull, float turn, float drift, bool crisis)
    {
        if (Muted)
        {
            DropUpcoming();
            return;
        }

        if (now < _next - PrepareAhead)
            return;

        var fits = _upcoming != null && Fits(_upcoming, source, drift);
        if (fits)
            _upcomingFitted = now;

        if (_upcoming == null || !fits && now >= _upcomingFitted + KeepMisfit)
        {
            DropUpcoming();
            if (now < _nextPick)
                return;

            _upcoming = Pick(source, drift);
            if (_upcoming == null)
            {
                _nextPick = now + RetryPick;
                return;
            }

            fits = true;
            _upcomingFitted = now;
            foreach (var (part, path) in _upcoming.Stems)
            {
                var turned = _upcoming.Turned.TryGetValue(part, out var turnedPath) ? new Stem(turnedPath) : null;
                _upcomingVoices[part] = new Voice(new Stem(path), turned);
            }
        }

        _upcomingUntil = now + KeepUpcoming;
        if (!fits)
            return;

        var ready = true;
        for (var i = 0; i < Order.Length; i++)
        {
            if (_upcomingVoices.TryGetValue(Order[i], out var voice))
                ready &= LoadHeard(voice, Target(i, voice, pull, turn, crisis));
        }

        if (now >= _next && ready)
            StartSong();
    }

    /// <summary>How loud a voice should be, and how far turned, by its place in the order.</summary>
    private static (float Gain, float Turned) Target(int i, Voice voice, float pull, float turn, bool crisis)
    {
        // Each voice comes in at its own point in the pull, the lowest last; in crisis only the soprano stays.
        var gain = crisis ? (i == 0 ? 1f : 0f) : Math.Clamp((pull - i * 0.15f) / 0.12f, 0f, 1f);
        // And each turns at its own point, the soprano last.
        var turned = voice.Turned != null ? Math.Clamp(turn * 1.4f - (Order.Length - 1 - i) * 0.1f, 0f, 1f) : 0f;
        return (gain, turned);
    }

    /// <summary>Has the stems a voice is about to be heard from decoded; true once they are. The rest take up no memory.</summary>
    private bool LoadHeard(Voice voice, (float Gain, float Turned) target)
    {
        if (target.Gain <= 0f)
            return true;

        var ready = true;
        if (voice.Turned != null)
        {
            if (target.Turned > 0f)
                ready = Load(voice.Turned);
            else if (_timing.CurTime < _bracedUntil)
                Load(voice.Turned);
        }

        // A turned stem that couldn't be loaded leaves its voice clean.
        if (target.Turned < 1f || voice.Turned?.Load is { Ready: true, Audio: null })
            ready &= Load(voice.Clean);
        return ready;
    }

    private bool Load(Stem stem)
    {
        stem.Quiet = 0f;
        stem.Load ??= _preload.Load(stem.Path);
        return stem.Load.Ready;
    }

    /// <summary>Gives a stem's memory back once nothing has needed it for a while.</summary>
    private void Rest(Stem stem, float frameTime)
    {
        stem.Quiet += frameTime;
        if (stem.Load != null && stem.Quiet > KeepQuiet)
            Release(stem);
    }

    private void DropUpcoming()
    {
        if (_upcoming == null)
            return;

        Release(_upcomingVoices);
        _upcoming = null;
    }

    /// <summary>Stops every stem and gives its memory back.</summary>
    private void Release(Dictionary<string, Voice> voices)
    {
        foreach (var stem in StemsOf(voices))
        {
            Release(stem);
        }

        voices.Clear();
    }

    private void Release(Stem stem)
    {
        _audio.Stop(stem.Player);
        if (stem.Load != null)
            _preload.Release(stem.Load, stem.Player);
        stem.Load = null;
        stem.Player = null;
    }

    private static IEnumerable<Stem> StemsOf(Dictionary<string, Voice> voices)
    {
        foreach (var voice in voices.Values)
        {
            yield return voice.Clean;
            if (voice.Turned != null)
                yield return voice.Turned;
        }
    }

    /// <summary>What a piece is a recording of: several prototypes can share one, each for its own source.</summary>
    private static ResPath? Recording(WGCodaSongPrototype song)
    {
        return song.Stems.Count == 0 ? null : song.Stems.Values.First();
    }

    /// <summary>Whether a piece is one for this source, or with no source for this Drift.</summary>
    private static bool Fits(WGCodaSongPrototype song, string? source, float drift)
    {
        if (source != null)
            return song.Source == source;

        // A drift below zero is a ghost's: any piece the Coda sings to the drifting will do.
        return song.Source == null && (drift < 0f || drift >= song.MinDrift && drift <= song.MaxDrift);
    }

    private WGCodaSongPrototype? Pick(string? source, float drift)
    {
        var pool = _proto.EnumeratePrototypes<WGCodaSongPrototype>().Where(s => Fits(s, source, drift)).ToList();
        // With another to choose from, never the same recording twice running.
        if (pool.Any(s => Recording(s) != _lastSong))
            pool.RemoveAll(s => Recording(s) == _lastSong);
        if (pool.Count == 0)
            return null;

        var pick = _random.NextFloat(0f, pool.Sum(s => s.Weight));
        foreach (var song in pool)
        {
            pick -= song.Weight;
            if (pick <= 0f)
                return song;
        }

        return pool[^1];
    }

    /// <summary>Starts the piece made ready; the stems it opens with start together from the first mix.</summary>
    private void StartSong()
    {
        if (_upcoming == null)
            return;

        _song = _upcoming;
        _upcoming = null;
        (_voices, _upcomingVoices) = (_upcomingVoices, _voices);
        _stems.AddRange(StemsOf(_voices));
        _lastSong = Recording(_song);
        _started = _timing.CurTime;
    }

    /// <summary>Starts every decoded stem that isn't playing yet, in step with those that are.</summary>
    private void PlayReady(WGCodaSongPrototype song)
    {
        var waiting = false;
        foreach (var stem in _stems)
        {
            waiting |= stem.Player == null && stem.Load?.Audio != null;
        }

        if (!waiting)
            return;

        _joining.Clear();
        AudioComponent? lead = null;
        foreach (var stem in _stems)
        {
            // One the engine had no source left for never moves, so it can't lead.
            if (stem.Player != null)
            {
                if (lead == null && TryComp<AudioComponent>(stem.Player, out var audio) && audio.Playing && audio.PlaybackPosition > 0f)
                    lead = audio;
                continue;
            }

            if (stem.Load?.Audio is not { } stream)
                continue;

            // Without a file name, so that nothing plays it again by one: that would decode it on the main thread and cache it.
            var audioParams = AudioParams.Default.WithVolume(Silent).WithLoop(song.Loops > 1).WithPlayOffset(Elapsed(song));
            if (_audio.PlayGlobal(stream, null, audioParams) is not { } playing)
                continue;

            stem.Player = playing.Entity;
            _joining.Add(playing.Component);
        }

        if (_joining.Count == 0)
            return;

        // OpenAL moves every source on together, a few hundredths of a second at a time. If it did so in between, the
        // stems set before and after would be that far apart for good, so set them again.
        lead ??= _joining[0];
        for (var i = 0; i < 5; i++)
        {
            var position = lead.PlaybackPosition;
            foreach (var audio in _joining)
            {
                if (audio != lead)
                    audio.PlaybackPosition = position;
            }

            if (MathHelper.CloseTo(lead.PlaybackPosition, position))
                break;
        }
    }

    /// <summary>How far into its stems the piece should be, by the clock; from the top if it has only just begun.</summary>
    private float Elapsed(WGCodaSongPrototype song)
    {
        var elapsed = (float) (_timing.CurTime - _started).TotalSeconds;
        return elapsed < 1f ? 0f : elapsed % song.Seconds;
    }

    private void StopSong()
    {
        Release(_voices);
        _stems.Clear();
        _song = null;
        _turnWaiting = false;
        _cutShort = false;
    }

    /// <summary>Sets every stem's volume from the pull, the turn and each part's place in the order.</summary>
    private void Mix(float pull, float turn, float drift, float frameTime, float danger, bool crisis, bool heart)
    {
        // Under combat music the choir sits back, and sinks further the closer the listener is to death; a heart's
        // song holds combat music off instead.
        var combat = _music.WgCombatMusicPlaying && !heart;
        var duck = combat ? -2f - 8f * danger : -5f * danger;
        // Each piece swells in from nothing and ebbs away before it ends, so no piece starts or stops abruptly.
        var elapsed = (float) (_timing.CurTime - _started).TotalSeconds;
        var left = _song != null ? _song.Length - elapsed : PieceFade;
        var piece = Smooth(MathF.Min(elapsed, left) / PieceFade);
        // Far off and faint at first, near and full at the top.
        var master = (-10f + 16f * pull) + duck + 20f * MathF.Log10(MathF.Max(0.001f, _musicVolume * _fade * piece));
        if (crisis)
            master += combat ? 10f : 6f;
        // The stems keep running muted for a while so they stay together, and come back as soon as they can be heard.
        if (Muted)
            master = Silent;

        // A piece on its way out takes on no more voices.
        if (_song != null && left > PieceFade)
            PlayReady(_song);

        _turnWaiting = false;
        for (var i = 0; i < Order.Length; i++)
        {
            if (!_voices.TryGetValue(Order[i], out var voice))
                continue;

            var (target, turned) = Target(i, voice, pull, turn, crisis);
            if (left > PieceFade)
            {
                if (!Muted)
                    LoadHeard(voice, (target, turned));
                if (target > 0f && turned > 0f && voice.Turned?.Load is { Ready: false })
                    _turnWaiting = true;
                Rest(voice.Clean, frameTime);
                if (voice.Turned != null)
                    Rest(voice.Turned, frameTime);
            }

            // While the stem a voice is turning to is still being decoded, it stays as it is.
            var clean = voice.Clean.Player;
            var bent = voice.Turned?.Player;
            if ((turned > voice.TurnedGain ? bent : clean) == null)
                turned = voice.TurnedGain;

            // One with no stem to be heard from waits at nothing, on the side it will join, so that it swells in.
            var heard = (clean != null ? 1f - voice.TurnedGain : 0f) + (bent != null ? voice.TurnedGain : 0f);
            if (heard < 0.05f)
            {
                voice.Gain = 0f;
                voice.TurnedGain = turned;
            }

            voice.Gain += (target - voice.Gain) * MathF.Min(1f, frameTime * 0.8f);
            voice.TurnedGain += (turned - voice.TurnedGain) * MathF.Min(1f, frameTime * 1.5f);
            _audio.SetVolume(clean, Decibels(voice.Gain * (1f - voice.TurnedGain), master));
            _audio.SetVolume(bent, Decibels(voice.Gain * voice.TurnedGain, master));
        }
    }

    private static float Smooth(float u)
    {
        u = Math.Clamp(u, 0f, 1f);
        return u * u * (3f - 2f * u);
    }

    private static float Decibels(float gain, float master)
    {
        return gain <= 0.001f ? Silent : master + 20f * MathF.Log10(gain);
    }
}
