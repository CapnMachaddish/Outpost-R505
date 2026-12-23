using System.Numerics;
using Content.Shared._WG.WolfChem.Narcotics;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Content.Client._WG.DisplayOptions;

namespace Content.Client._WG.WolfChem.Narcotics;

/// <summary>Mix active families against one source image. Both organic and synthetic vision share one trail history.</summary>
public sealed partial class WGIntoxicationOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> HighShader = "WGIntoxication";

    private static readonly ProtoId<ShaderPrototype> NeurowareShader = "WGNeuroware";

    private static readonly ProtoId<ShaderPrototype> TrailShader = "WGIntoxicationTrail";

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => _visible || _crash >= 0.01f;

    /// <summary>How fast the drawn intensity follows the target, per second.</summary>
    private const float Follow = 1.5f;

    /// <summary>How fast the heavy and overdose looks come in or go, per second.</summary>
    private const float PhaseFollow = 2.5f;

    /// <summary>How fast a phase kick fades, per second.</summary>
    private const float KickFade = 1.2f;

    /// <summary>
    /// Share of the last trail frame kept each frame at 60 fps, in the heavy phase and in an overdose. Families left
    /// out leave no trails.
    /// </summary>
    private static readonly Dictionary<WGDrugFamily, (float Heavy, float Overdose)> Trails = new()
    {
        [WGDrugFamily.Psychedelic] = (0.85f, 0.93f),
        [WGDrugFamily.Opioid] = (0.7f, 0.88f),
        [WGDrugFamily.Cannabinoid] = (0.6f, 0.85f),
        [WGDrugFamily.Alcohol] = (0.35f, 0.65f),
        [WGDrugFamily.Empathogen] = (0.55f, 0.8f),
        [WGDrugFamily.Aphrodisiac] = (0.55f, 0.8f),
        [WGDrugFamily.Stimulant] = (0f, 0.65f),
    };

    /// <summary>How far old trail frames drift outwards each frame.</summary>
    private const float TrailSpread = 0.0015f;
    private const float PsychedelicSpread = 0.004f;

    private readonly ShaderInstance _shader;
    private readonly ShaderInstance _neurowareShader;
    private readonly ShaderInstance _trailShader;
    private readonly WGIntoxicationSystem _system;

    // Each shader input contains intensity, heavy phase, overdose phase and the transient kick.
    private static readonly string[] Channels =
    {
        "stimulant", "opioid", "psychedelic", "empathogen", "cannabinoid", "combatDrug", "nicotine", "alcohol",
        "aphrodisiac",
    };

    private readonly WGDominantHigh?[] _targets = new WGDominantHigh?[Channels.Length];
    private readonly Vector4[] _states = new Vector4[Channels.Length];
    private readonly WGDrugPhase[] _phases = new WGDrugPhase[Channels.Length];
    private readonly float[] _rates = new float[Channels.Length];
    private EntityUid? _owner;
    private bool _visible;
    private bool _synthetic;
    private float _crash;
    private float _trail;
    private float _frameSeconds;

    /// <summary>Current visual intensity after easing, independent of the dominant high for sound and chat.</summary>
    public float Intensity(WGDrugFamily family) => _states[(int) family].X;

    /// <summary>One trail envelope for the entire viewport.</summary>
    public float Persistence => _config.GetCVar(CCVars.ReducedMotion) ? 0f : _trail;

    private IRenderTexture? _trailA;
    private IRenderTexture? _trailB;
    private bool _trailFlip;
    private bool _trailValid;

    public WGIntoxicationOverlay(WGIntoxicationSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        ZIndex = 1;
        _shader = _proto.Index(HighShader).InstanceUnique();
        _neurowareShader = _proto.Index(NeurowareShader).InstanceUnique();
        _trailShader = _proto.Index(TrailShader).InstanceUnique();
    }

    internal void Advance(float dt)
    {
        if (_owner != _player.LocalEntity)
        {
            _owner = _player.LocalEntity;
            _trailValid = false;
            _trail = _crash = 0f;
            Array.Clear(_states);
            Array.Clear(_phases);
        }

        Array.Clear(_targets);
        var targetCrash = 0f;
        if (_owner is { } local && _entities.TryGetComponent(local, out WGIntoxicationComponent? comp))
        {
            _synthetic = _system.IsNeurowareHost(local);
            _system.CollectHighs(comp, _targets);
            foreach (var profile in _system.ActiveCrashes(comp))
            {
                if (_proto.TryIndex(profile, out var proto) && proto.Crash != null)
                    targetCrash = Math.Max(targetCrash, proto.Crash.Overlay);
            }
        }

        _frameSeconds = dt;
        var step = Math.Min(1f, dt * Follow);
        var phaseStep = Math.Min(1f, dt * PhaseFollow);
        _crash += (targetCrash - _crash) * step;
        var targetTrail = 0f;
        _visible = false;
        for (var index = 0; index < Channels.Length; index++)
        {
            var high = _targets[index];
            var phase = high?.Phase ?? WGDrugPhase.None;
            var state = _states[index];
            if (high == null && state == Vector4.Zero)
                continue;

            if (high is { } active)
                _rates[index] = 1.2f + 0.6f * active.Tier;
            if (phase > _phases[index])
                state.W = 1f;
            _phases[index] = phase;
            state.X += ((high?.Strength ?? 0f) - state.X) * step;
            state.Y += ((phase >= WGDrugPhase.Heavy ? 1f : 0f) - state.Y) * phaseStep;
            state.Z += ((phase == WGDrugPhase.Overdose ? 1f : 0f) - state.Z) * phaseStep;
            state.W = Math.Max(0f, state.W - dt * KickFade);
            _states[index] = high == null && state.X < 0.005f ? Vector4.Zero : state;
            if (state.X < 0.005f)
                continue;

            _visible = true;
            if (Trails.TryGetValue((WGDrugFamily) index, out var trail))
            {
                var persistence = (trail.Heavy * state.Y + (trail.Overdose - trail.Heavy) * state.Z)
                    * (0.5f + 0.5f * state.X);
                targetTrail = Math.Max(targetTrail, persistence);
            }
        }

        _trail += (targetTrail - _trail) * phaseStep;
        if (!RequestScreenTexture || Persistence < 0.01f)
            _trailValid = false;
    }

    /// <summary>Organic soft focus shares the final kernel with other screen effects.</summary>
    internal void Collect(EntityUid owner, ref WGWorldEffects effects)
    {
        if (_owner != owner || _synthetic)
            return;

        var opioid = _states[(int) WGDrugFamily.Opioid];
        effects.Soften(opioid.X * (0.35f + 0.65f * opioid.Y));
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args) =>
        RequestScreenTexture && _owner == _player.LocalEntity
        && _entities.TryGetComponent(_owner, out EyeComponent? eye) && args.Viewport.Eye == eye.Eye;

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        var handle = args.WorldHandle;
        var motion = !_config.GetCVar(CCVars.ReducedMotion);
        Texture screen = ScreenTexture;
        if (motion && _trail > 0.01f)
            screen = Trail(handle, ScreenTexture, MathF.Pow(_trail, _frameSeconds * 60f));
        else
            _trailValid = false;

        var shader = _synthetic ? _neurowareShader : _shader;
        shader.SetParameter("SCREEN_TEXTURE", screen);
        for (var index = 0; index < Channels.Length; index++)
            shader.SetParameter(Channels[index], _states[index]);
        shader.SetParameter("crash", _crash);
        shader.SetParameter("motion", motion ? 1f : 0f);
        shader.SetParameter("pulseRates", new Vector2(_rates[(int) WGDrugFamily.Stimulant], _rates[(int) WGDrugFamily.Combat]));
        handle.UseShader(shader);
        handle.DrawRect(args.WorldBounds, Color.White);
        handle.UseShader(null);
    }

    /// <summary>
    /// Blends the screen into the trail frame, ping-ponging between two targets, and returns the blended frame. The
    /// trail holds the world before the effect, so the effect never feeds back into itself.
    /// </summary>
    private Texture Trail(DrawingHandleWorld handle, Texture screen, float persistence)
    {
        var size = screen.Size;
        if (_trailA == null || _trailB == null || _trailA.Size != size)
        {
            _trailA?.Dispose();
            _trailB?.Dispose();
            var format = new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb);
            _trailA = _clyde.CreateRenderTarget(size, format, name: "wg-intoxication-trail-a");
            _trailB = _clyde.CreateRenderTarget(size, format, name: "wg-intoxication-trail-b");
            _trailValid = false;
        }

        var (from, to) = _trailFlip ? (_trailB, _trailA) : (_trailA, _trailB);
        _trailFlip = !_trailFlip;

        _trailShader.SetParameter("SCREEN_TEXTURE", screen);
        _trailShader.SetParameter("HISTORY", from.Texture);
        _trailShader.SetParameter("persistence", _trailValid ? persistence : 0f);
        _trailShader.SetParameter("spread", TrailSpread + (PsychedelicSpread - TrailSpread) * Intensity(WGDrugFamily.Psychedelic));
        handle.RenderInRenderTarget(to, () =>
        {
            handle.UseShader(_trailShader);
            handle.SetTransform(Matrix3x2.Identity);
            handle.DrawRect(new Box2(0, 0, size.X, size.Y), Color.White);
            handle.UseShader(null);
        }, null);

        _trailValid = true;
        return to.Texture;
    }

    protected override void DisposeBehavior()
    {
        _trailA?.Dispose();
        _trailB?.Dispose();
        base.DisposeBehavior();
    }
}
