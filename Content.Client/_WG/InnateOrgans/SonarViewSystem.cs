using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared.Bed.Sleep;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Audio.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.InnateOrgans;

/// <summary>A sound on its way out from where it was made. What it has passed shows for a while.</summary>
public record struct SonarWave(EntityCoordinates At, TimeSpan Start, float Reach, float Strength, bool Click);

/// <summary>
/// Turns the player's own clicks and every sound they can hear into waves for <see cref="SonarOverlay"/>,
/// and puts the overlay and <see cref="SonarWindowFilter"/> up while they have sonar.
/// </summary>
public sealed partial class SonarViewSystem : EntitySystem
{
    /// <summary>Tiles a wave travels in a second.</summary>
    public const float Speed = 16f;

    /// <summary>Seconds it takes for what a wave found to fade to about a third.</summary>
    public const float Fade = 1.6f;

    /// <summary>The most waves at once; the shader has room for no more.</summary>
    public const int MaxWaves = 24;

    private static readonly TimeSpan ListenInterval = TimeSpan.FromSeconds(0.05);
    private static readonly TimeSpan HumInterval = TimeSpan.FromSeconds(1.5);

    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly Dictionary<EntityUid, TimeSpan> _heard = new();
    private readonly List<EntityUid> _gone = new();
    private SonarWindowFilter? _filter;
    private TimeSpan _nextListen;

    public readonly List<SonarWave> Waves = new();

    /// <summary>True with reduced motion: waves arrive at once, without a ring or static.</summary>
    public bool Still { get; private set; }

    /// <summary>Whether the player can hear anything at all right now.</summary>
    public bool Hearing { get; private set; }

    /// <summary>Whether the player is deaf, which fills their view with static.</summary>
    public bool Deaf { get; private set; }

    /// <summary>Whether the player sees by sonar.</summary>
    public bool Active => _filter != null;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, CCVars.ReducedMotion, motion => Still = motion, true);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => Stop());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        Stop();
    }

    private void Start()
    {
        _overlays.AddOverlay(new SonarOverlay(this));
        _filter = new SonarWindowFilter();
        _filter.Attach();
    }

    private void Stop()
    {
        if (_filter == null)
            return;

        _overlays.RemoveOverlay<SonarOverlay>();
        _filter.Detach();
        _filter = null;
        Waves.Clear();
        _heard.Clear();
    }

    public override void FrameUpdate(float frameTime)
    {
        if (_player.LocalEntity is not { } player || !TryComp<WGSonarSightComponent>(player, out var sonar))
        {
            Stop();
            return;
        }

        if (!Active)
            Start();

        _filter!.KeepOnTop();
        Deaf = HasComp<DeafComponent>(player);
        Hearing = sonar.Air && !Deaf && !HasComp<SleepingComponent>(player);
        var now = _timing.RealTime;
        for (var i = Waves.Count - 1; i >= 0; i--)
        {
            if (Age(Waves[i]) > Waves[i].Reach / Speed + Fade * 4f)
                Waves.RemoveAt(i);
        }

        if (!Hearing)
        {
            Waves.Clear();
            return;
        }

        if (now < _nextListen)
            return;

        _nextListen = now + ListenInterval;
        Listen(player, now);
    }

    /// <summary>Seconds a wave has been out.</summary>
    public float Age(SonarWave wave) => (float) (_timing.RealTime - wave.Start).TotalSeconds;

    /// <summary>Starts the wave of the player's own click.</summary>
    public void Click(EntityCoordinates at, float range)
    {
        if (Hearing)
            Add(new SonarWave(at, _timing.RealTime, range, 1f, true));
    }

    private void Listen(EntityUid player, TimeSpan now)
    {
        var ears = _transform.GetMapCoordinates(player);
        var query = EntityQueryEnumerator<AudioComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var sound, out var xform))
        {
            if (sound.Global || sound.State != AudioState.Playing || _heard.TryGetValue(uid, out var next) && now < next)
                continue;

            var at = _transform.GetMapCoordinates(uid, xform);
            if (!at.InRange(ears, sound.Params.MaxDistance))
                continue;

            _heard[uid] = now + HumInterval;
            var reach = ReachOf(sound.Params.Volume);
            Add(new SonarWave(_transform.GetMoverCoordinates(uid, xform), now, reach, Math.Min(0.9f, 0.3f + reach * 0.13f), false));
        }

        _gone.Clear();
        foreach (var (uid, next) in _heard)
        {
            if (next + HumInterval < now)
                _gone.Add(uid);
        }

        foreach (var uid in _gone)
        {
            _heard.Remove(uid);
        }
    }

    /// <summary>How far around it a sound shows things, by its volume in decibels.</summary>
    public static float ReachOf(float volume) => Math.Clamp(3.5f + volume * 0.2f, 1.2f, 6f);

    /// <summary>Adds a wave, in place of the oldest noise if there is no room. A click only gives way to another.</summary>
    private void Add(SonarWave wave)
    {
        if (Waves.Count >= MaxWaves)
        {
            var oldest = Waves.FindIndex(old => !old.Click);
            Waves.RemoveAt(Math.Max(oldest, 0));
        }

        Waves.Add(wave);
    }
}
