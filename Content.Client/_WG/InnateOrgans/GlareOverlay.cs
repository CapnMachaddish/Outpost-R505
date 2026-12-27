using Content.Shared._WG.InnateOrgans;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.InnateOrgans;

/// <summary>Keeps how much the light hurts the local player's eyes, and what is left of the last sudden light.</summary>
public sealed partial class GlareOverlaySystem : EntitySystem
{
    /// <summary>The rise in glare that whites the view out.</summary>
    private const float SearFrom = 0.3f;

    /// <summary>Seconds for a white-out to fade to about a third.</summary>
    private const float SearFade = 0.8f;

    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;

    private float _goal;

    /// <summary>From 0 for none to 1 for blinding, eased.</summary>
    public float Glare { get; private set; }

    /// <summary>What is left of a white-out, from 0 to 1.</summary>
    public float Sear { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(OnAttached);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => Clear());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        Clear();
    }

    /// <summary>The light a player comes to in isn't a sudden one.</summary>
    private void OnAttached(LocalPlayerAttachedEvent args)
    {
        Clear();
        _goal = CompOrNull<WGLightBlindEyesComponent>(args.Entity)?.Glare ?? 0f;
    }

    private void Clear()
    {
        _goal = 0f;
        Glare = 0f;
        Sear = 0f;
        _overlays.RemoveOverlay<GlareOverlay>();
    }

    public override void FrameUpdate(float frameTime)
    {
        var goal = TryComp<WGLightBlindEyesComponent>(_player.LocalEntity, out var eyes) ? eyes.Glare : 0f;
        if (goal <= 0f && Glare <= 0f)
            return;

        // No white-out with reduced motion, only the glare itself.
        if (eyes is { Settled: true } && goal - _goal >= SearFrom && !_config.GetCVar(CCVars.ReducedMotion))
            Sear = MathF.Min(1f, 0.5f + goal - _goal);

        _goal = goal;
        Sear *= MathF.Exp(-frameTime / SearFade);
        Glare += (goal - Glare) * (1f - MathF.Exp(-3f * frameTime));
        if (goal <= 0f && Glare < 0.01f)
            Clear();
        else if (!_overlays.HasOverlay<GlareOverlay>())
            _overlays.AddOverlay(new GlareOverlay(this));
    }
}

/// <summary>Bright things bloom white and wash out what is near them.</summary>
public sealed partial class GlareOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> Shader = "WGGlare";

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly GlareOverlaySystem _glare;
    private readonly ShaderInstance _shader;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;

    public GlareOverlay(GlareOverlaySystem glare)
    {
        IoCManager.InjectDependencies(this);
        _glare = glare;
        _shader = _prototypes.Index(Shader).InstanceUnique();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _entities.TryGetComponent(_player.LocalEntity, out EyeComponent? eye) && args.Viewport.Eye == eye.Eye;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("glare", _glare.Glare);
        _shader.SetParameter("sear", _glare.Sear);
        args.WorldHandle.UseShader(_shader);
        args.WorldHandle.DrawRect(args.WorldBounds, Color.White);
        args.WorldHandle.UseShader(null);
    }
}
