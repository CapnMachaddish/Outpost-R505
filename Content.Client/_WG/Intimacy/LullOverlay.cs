using Content.Shared._WG.Intimacy;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Intimacy;

/// <summary>Keeps how limp the local player feels, for their sight, their hearing and the words they read.</summary>
public sealed partial class LullOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;

    /// <summary>From 0 for not at all to 1 for limp, eased so that nothing jumps.</summary>
    public float Strength { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(_ => Clear());
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => Clear());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        Clear();
    }

    private void Clear()
    {
        Strength = 0f;
        _overlays.RemoveOverlay<LullOverlay>();
    }

    public override void FrameUpdate(float frameTime)
    {
        var goal = TryComp<WGGlandLulledComponent>(_player.LocalEntity, out var lull)
            ? (lull.Depth + 1f) / WGGlandLulledComponent.Depths.Length
            : 0f;
        if (goal <= 0f && Strength <= 0f)
            return;

        // Creeps up on them, and lets go quicker.
        Strength += (goal - Strength) * (1f - MathF.Exp(-(goal > 0f ? 0.35f : 1.5f) * frameTime));
        if (goal <= 0f && Strength < 0.01f)
            Clear();
        else if (!_overlays.HasOverlay<LullOverlay>())
            _overlays.AddOverlay(new LullOverlay(this));
    }
}

/// <summary>A heavy, drowsy view: soft towards the edges, slowly doubling, with the eyelids sinking.</summary>
public sealed partial class LullOverlay : Overlay
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private static readonly ProtoId<ShaderPrototype> Shader = "WGLull";

    private readonly LullOverlaySystem _lull;
    private readonly ShaderInstance _shader;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;

    public LullOverlay(LullOverlaySystem lull)
    {
        IoCManager.InjectDependencies(this);
        _lull = lull;
        _shader = _prototypes.Index(Shader).InstanceUnique();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _cfg.GetCVar(InteractionPreferences.ScreenEffects)
            && _entities.TryGetComponent(_player.LocalEntity, out EyeComponent? eye)
            && args.Viewport.Eye == eye.Eye;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("strength", _lull.Strength);
        _shader.SetParameter("motion", _cfg.GetCVar(CCVars.ReducedMotion) ? 0f : 1f);
        args.WorldHandle.UseShader(_shader);
        args.WorldHandle.DrawRect(args.WorldBounds, Color.White);
        args.WorldHandle.UseShader(null);
    }
}
