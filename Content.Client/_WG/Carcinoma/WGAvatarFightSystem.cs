using System.Numerics;
using Content.Client.Audio;
using Content.Shared._Mono.CCVar;
using Content.Shared._WG.Carcinoma;
using Content.Shared.Damage;
using Content.Shared.Mobs.Systems;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Carcinoma;

/// <summary>Show the nearest living Avatar's health and hold the normal soundtrack during the encounter.</summary>
public sealed partial class WGAvatarFightSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ContentAudioSystem _music = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private float _gain;

    /// <summary>Health fraction shown on the HUD, or null outside the encounter.</summary>
    public float? Health { get; private set; }

    /// <summary>Show at least one percent while the Avatar is still alive.</summary>
    public int HealthPercent => Health is { } health ? Math.Clamp((int) MathF.Round(100f * health), 1, 100) : 0;

    /// <summary>The local fight track, if audible.</summary>
    public EntityUid? Stream { get; private set; }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        UpdatesOutsidePrediction = true;
        _overlays.AddOverlay(new WGAvatarHealthOverlay(this));
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        StopTrack();
        _overlays.RemoveOverlay<WGAvatarHealthOverlay>();
        base.Shutdown();
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_timing.IsFirstTimePredicted)
            return;

        var boss = FindAvatar();
        var gain = _cfg.GetCVar(MonoCVars.CombatMusicVolume);
        if (boss == null || gain <= 0f || !_cfg.GetCVar(MonoCVars.CombatMusicEnabled) ||
            _music.WgAvatarSilenced)
        {
            StopTrack();
            return;
        }

        if (Stream is not { } stream || Deleted(stream))
        {
            var track = _prototypes.Index(boss.Track);
            var parameters = AudioParams.Default.WithLoop(true).WithVolume(SharedAudioSystem.GainToVolume(gain));
            Stream = _audio.PlayGlobal(new ResolvedPathSpecifier(track.Path), Filter.Local(), false, parameters)?.Entity;
            if (Stream == null)
            {
                _music.ResumeMusicWolfgate(WgMusicPauseReason.Avatar);
                return;
            }

            _gain = gain;
            _music.PauseMusicWolfgate(WgMusicPauseReason.Avatar);
            return;
        }

        if (_gain != gain)
        {
            _gain = gain;
            _audio.SetVolume(stream, SharedAudioSystem.GainToVolume(gain));
        }

        _music.EnforceMusicPauseWolfgate();
    }

    /// <summary>Use the replicated damage and death threshold, including when a ghost takes control.</summary>
    private WGHeartAvatarComponent? FindAvatar()
    {
        Health = null;
        if (_player.LocalEntity is not { } viewer || !_mobs.IsAlive(viewer) ||
            Transform(viewer).GridUid is not { } grid)
            return null;

        var nearest = float.MaxValue;
        WGHeartAvatarComponent? result = null;
        var query = EntityQueryEnumerator<WGHeartAvatarComponent, DamageableComponent>();
        while (query.MoveNext(out var uid, out var avatar, out var damage))
        {
            if (Transform(uid).GridUid != grid || !_mobs.IsAlive(uid))
                continue;

            var distance = Vector2.DistanceSquared(_transform.GetWorldPosition(viewer), _transform.GetWorldPosition(uid));
            if (distance > avatar.Range * avatar.Range || distance >= nearest ||
                !_thresholds.TryGetDeadThreshold(uid, out var threshold) || threshold.Value <= 0)
                continue;

            nearest = distance;
            result = avatar;
            Health = Math.Clamp(1f - damage.TotalDamage.Float() / threshold.Value.Float(), 0f, 1f);
        }

        return result;
    }

    private void StopTrack()
    {
        if (Stream == null)
            return;

        Stream = _audio.Stop(Stream);
        _music.ResumeMusicWolfgate(WgMusicPauseReason.Avatar);
    }
}
