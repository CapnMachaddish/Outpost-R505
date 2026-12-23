using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.DisplayOptions;

/// <summary>One bounded world grade. Contributors share a single focus kernel and colour pass.</summary>
public struct WGWorldEffects
{
    public float Focus { get; private set; }
    public float Saturation { get; private set; }
    public float Reach { get; private set; }
    public Vector3 Edge { get; private set; }
    public Vector3 Midtones { get; private set; }
    public Vector3 Highlights { get; private set; }

    public readonly bool Active => Focus > 0.001f || Saturation > 0.001f
        || Edge.LengthSquared() + Midtones.LengthSquared() + Highlights.LengthSquared() > 0.000001f;

    /// <summary>Overlapping focus loss uses the stronger radius.</summary>
    public void Soften(float amount) => Focus = Math.Clamp(Math.Max(Focus, amount), 0f, 1f);

    /// <summary>Limit the total colour lift, even if several effects peak together.</summary>
    public void Grade(float saturation, Vector3 midtones, Vector3 highlights)
    {
        Saturation = Math.Min(0.65f, Saturation + Math.Max(0f, saturation));
        Midtones = Vector3.Clamp(Midtones + midtones, Vector3.Zero, new Vector3(0.18f));
        Highlights = Vector3.Clamp(Highlights + highlights, Vector3.Zero, new Vector3(0.28f));
    }

    /// <summary>Spread the edge tint from the corners toward the centre.</summary>
    public void TintEdges(float reach, Vector3 tint)
    {
        Reach = Math.Clamp(Math.Max(Reach, reach), 0f, 1f);
        Edge = Vector3.Clamp(Edge + tint, Vector3.Zero, new Vector3(0.4f));
    }
}

/// <summary>Collect fresh local contributions for the current player eye. No image history or network state.</summary>
public sealed partial class WGWorldEffectsSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IPlayerManager _player = default!;

    public delegate void Contributor(EntityUid owner, ref WGWorldEffects effects);
    public event Contributor? Collect;

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new WorldOverlay(this));
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<WorldOverlay>();
        base.Shutdown();
    }

    /// <summary>Sample only the currently controlled body, including in multi-viewport scenes.</summary>
    public WGWorldEffects Sample()
    {
        var effects = new WGWorldEffects();
        if (_player.LocalEntity is { } owner)
            Collect?.Invoke(owner, ref effects);
        return effects;
    }

    private sealed class WorldOverlay : Overlay
    {
        private static readonly ProtoId<ShaderPrototype> ShaderId = "WGWorldEffects";
        private readonly WGWorldEffectsSystem _system;
        private readonly ShaderInstance _shader;
        private WGWorldEffects _effects;

        public override OverlaySpace Space => OverlaySpace.WorldSpace;
        public override bool RequestScreenTexture => _effects.Active;

        public WorldOverlay(WGWorldEffectsSystem system)
        {
            _system = system;
            ZIndex = 2;
            _shader = system._prototypes.Index(ShaderId).InstanceUnique();
        }

        protected override bool BeforeDraw(in OverlayDrawArgs args)
        {
            if (!_system.TryComp(_system._player.LocalEntity, out EyeComponent? eye) || eye.Eye != args.Viewport.Eye)
                return false;

            _effects = _system.Sample();
            return _effects.Active;
        }

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (ScreenTexture == null)
                return;

            _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
            _shader.SetParameter("focusLoss", _effects.Focus);
            _shader.SetParameter("saturationLift", _effects.Saturation);
            _shader.SetParameter("reach", _effects.Reach);
            _shader.SetParameter("edgeTint", _effects.Edge);
            _shader.SetParameter("midTint", _effects.Midtones);
            _shader.SetParameter("lightTint", _effects.Highlights);
            var handle = args.WorldHandle;
            handle.UseShader(_shader);
            handle.DrawRect(args.WorldBounds, Color.White);
            handle.UseShader(null);
        }
    }
}
