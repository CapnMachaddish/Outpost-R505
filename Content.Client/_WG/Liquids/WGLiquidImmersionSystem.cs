using Content.Shared._WG.Liquids;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.CCVar;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.Liquids;

/// <summary>What the local player can hear and see at the current waterline.</summary>
public readonly record struct WGWaterView(float Feet, float Submerged, bool Sea, bool Beach, int Bubbles)
{
    /// <summary>Fraction of the way from the surface to the deepest trench.</summary>
    public float Darkness => Math.Clamp(Submerged / 8f, 0f, 1f);
}

/// <summary>Local water sounds and scenery, independent of server simulation and prediction.</summary>
public sealed partial class WGLiquidImmersionSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private WGLiquidSystem _liquids = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedInternalsSystem _internals = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    private static readonly SoundSpecifier Surf = new SoundPathSpecifier("/Audio/_CE/Ambience/water.ogg");
    private static readonly SoundSpecifier Splash = new SoundPathSpecifier("/Audio/Effects/Fluids/watersplash.ogg");
    private WGOceanOverlay _overlay = default!;
    private TimeSpan _next;
    private EntityUid? _loop;
    private float _gain;
    private float _muffle;
    private WGWaterView _view;

    /// <summary>Occlusion applied to the local surf loop at the last listener update.</summary>
    public float SurfOcclusion => _view.Submerged > 0 ? 6f : 0f;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesOutsidePrediction = true;
        UpdatesAfter.Add(typeof(Robust.Client.Audio.AudioSystem));
        _overlays.AddOverlay(_overlay = new WGOceanOverlay());
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnDetached);
    }

    public override void Shutdown()
    {
        Reset();
        _overlays.RemoveOverlay<WGOceanOverlay>();
        base.Shutdown();
    }

    /// <summary>Only a submerged head changes hearing. A dry deck on the lower map still holds air.</summary>
    public WGWaterView Sample(EntityUid uid)
    {
        if (!HasComp<MobStateComponent>(uid) || _mobs.IsDead(uid))
            return default;

        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !_liquids.Exposed(uid, xform, grid) ||
            !_turf.TryGetTileRef(xform.Coordinates, out var tile))
            return default;

        var def = _turf.GetContentTileDefinition(tile.Value);
        if (_liquids.OpenSea(grid, tile.Value.GridIndices))
            return new WGWaterView(0f, Math.Max(0.25f, def.WGBedDepth), true, false, BreathBubbles(uid));

        var beach = def.ID == "WGBeachSand";
        if (def.WGLiquidDepth <= 0f && !HasComp<WGLiquidSurfaceComponent>(grid))
            return new WGWaterView(0f, 0f, false, beach, 0);

        var water = _liquids.Contact(uid);
        var sea = water.Infinite && def.WGSeabedTile != null;
        var under = _liquids.HeadUnder(uid, water);
        return new WGWaterView(water.Depth, under ? 0.25f : 0f, sea, beach, under ? BreathBubbles(uid) : 0);
    }

    private int BreathBubbles(EntityUid uid) =>
        !HasComp<InternalsComponent>(uid) ? 0 : _internals.AreInternalsWorking(uid) ? 6 : 3;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_time.IsFirstTimePredicted || _time.CurTime < _next || _player.LocalEntity is not { } uid)
            return;

        _next = _time.CurTime + TimeSpan.FromSeconds(0.1);
        var view = Sample(uid);
        if (_view.Sea && view.Sea && (_view.Submerged > 0) != (view.Submerged > 0))
            _audio.PlayGlobal(Splash, Filter.Local(), false, AudioParams.Default.WithVolume(-10f));

        _view = view;
        _overlay.Observe(Transform(uid), view, _time.RealTime);
        UpdateSurf(view);
    }

    /// <summary>Use a single local loop across beach, surface and seabed. Honour the ambience slider.</summary>
    private void UpdateSurf(WGWaterView view)
    {
        if (!view.Sea && !view.Beach && _loop == null)
            return;

        var target = view switch
        {
            { Beach: true } => 0.12f,
            { Sea: false } => 0f,
            { Submerged: > 0f } => 0.08f,
            { Feet: < WGSwimming.MinimumDepth } => 0.16f,
            _ => 0.065f,
        };
        target *= _cfg.GetCVar(CCVars.AmbienceVolume);
        _gain += Math.Clamp(target - _gain, -0.02f, 0.02f);
        if (_gain <= 0f)
        {
            StopSurf();
            return;
        }

        if (!TryComp<AudioComponent>(_loop, out var stream))
        {
            var sound = _audio.PlayGlobal(Surf, Filter.Local(), false,
                AudioParams.Default.WithLoop(true).WithVolume(SharedAudioSystem.GainToVolume(_gain)).WithPitchScale(0.8f));
            if (sound == null)
                return;
            _loop = sound.Value.Entity;
            stream = sound.Value.Component;
        }
        if (!MathHelper.CloseTo(stream.Gain, _gain))
            _audio.SetGain(_loop.Value, _gain, stream);
        if (stream.Occlusion != SurfOcclusion)
            stream.Occlusion = SurfOcclusion;
    }

    /// <summary>The engine recomputes occlusion before each frame. Keep stronger wall effects and skip global cues.</summary>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var target = _view.Submerged > 0f ? 3f + 3f * _view.Darkness : 0f;
        _muffle += Math.Clamp(target - _muffle, -18f * frameTime, 18f * frameTime);
        if (_muffle <= 0f)
            return;

        var sounds = EntityQueryEnumerator<AudioComponent>();
        while (sounds.MoveNext(out var uid, out var sound))
        {
            if (sound.Global || (sound.Flags & AudioFlags.NoOcclusion) != 0 ||
                Transform(uid).ParentUid == _player.LocalEntity)
                continue;
            sound.Occlusion = MathF.Max(sound.Occlusion, _muffle);
        }
    }

    private void StopSurf()
    {
        if (_loop is { } uid && TryComp<AudioComponent>(uid, out var stream))
        {
            _audio.SetGain(uid, 0f, stream);
            QueueDel(uid);
        }
        _loop = null;
        _gain = 0f;
    }

    private void OnDetached(LocalPlayerDetachedEvent args) => Reset();

    private void Reset()
    {
        StopSurf();
        _view = default;
        _muffle = 0f;
        _next = TimeSpan.Zero;
        _overlay.Clear();
    }
}
