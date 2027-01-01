using System.Numerics;
using Content.Shared._WG.Intimacy;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Intimacy;

/// <summary>Shows the trance overlay to a player who is under, and lets it fade when they come back.</summary>
public sealed partial class TranceOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGEntrancedComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(OnAttached);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnDetached);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<TranceOverlay>();
    }

    private void OnInit(Entity<WGEntrancedComponent> ent, ref ComponentInit args)
    {
        if (_player.LocalEntity == ent.Owner)
            Show();
    }

    private void OnAttached(LocalPlayerAttachedEvent args)
    {
        _overlays.RemoveOverlay<TranceOverlay>();
        if (HasComp<WGEntrancedComponent>(args.Entity))
            Show();
    }

    private void OnDetached(LocalPlayerDetachedEvent args) => _overlays.RemoveOverlay<TranceOverlay>();

    private void Show()
    {
        if (!_overlays.HasOverlay<TranceOverlay>())
            _overlays.AddOverlay(new TranceOverlay());
    }

    public override void FrameUpdate(float frameTime)
    {
        if (_overlays.TryGetOverlay<TranceOverlay>(out var overlay) && !overlay.Advance(frameTime))
            _overlays.RemoveOverlay(overlay);
    }
}

/// <summary>A dreamy view that stays clear around the hypnotist and sinks into violet elsewhere, more so at each depth.</summary>
public sealed partial class TranceOverlay : Overlay
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private static readonly ProtoId<ShaderPrototype> Shader = "WGTrance";

    private readonly ShaderInstance _shader;
    private readonly SharedTransformSystem _transform;
    private float _strength;

    /// <summary>Where the hypnotist is, eased so that the view doesn't jump with them.</summary>
    private Vector2? _focus;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;

    public TranceOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entities.System<SharedTransformSystem>();
        _shader = _prototypes.Index(Shader).InstanceUnique();
    }

    /// <summary>Eases towards the depth of the trance, or out of it.</summary>
    /// <returns>Whether there is anything left to draw.</returns>
    public bool Advance(float dt)
    {
        var goal = 0f;
        if (_entities.TryGetComponent(_player.LocalEntity, out WGEntrancedComponent? trance))
        {
            goal = (trance.Depth + 1f) / WGEntrancedComponent.Depths.Length;
            if (_entities.TryGetEntity(trance.Gaze, out var gaze) && _entities.TryGetComponent(gaze, out TransformComponent? there)
                && _entities.TryGetComponent(_player.LocalEntity, out TransformComponent? here) && here.MapID == there.MapID)
            {
                var place = _transform.GetWorldPosition(there);
                _focus = _focus is { } last && (place - last).LengthSquared() < 25f
                    ? Vector2.Lerp(last, place, 1f - MathF.Exp(-6f * dt))
                    : place;
            }
        }

        // Sinks in slowly, and lets go quickly.
        _strength += (goal - _strength) * (1f - MathF.Exp(-(goal > 0f ? 0.6f : 3f) * dt));
        return trance != null || _strength > 0.01f;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _strength > 0.01f
            && _cfg.GetCVar(InteractionPreferences.ScreenEffects)
            && _entities.TryGetComponent(_player.LocalEntity, out EyeComponent? eye)
            && args.Viewport.Eye == eye.Eye;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        var size = (Vector2) args.Viewport.Size;
        var focus = size / 2f;
        if (_focus is { } place)
        {
            focus = args.Viewport.WorldToLocal(place);
            focus.Y = size.Y - focus.Y; // Local space to fragment space.
            focus = Vector2.Clamp(focus, Vector2.Zero, size);
        }

        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("focus", focus);
        _shader.SetParameter("strength", _strength);
        _shader.SetParameter("motion", _cfg.GetCVar(CCVars.ReducedMotion) ? 0f : 1f);
        args.WorldHandle.UseShader(_shader);
        args.WorldHandle.DrawRect(args.WorldBounds, Color.White);
        args.WorldHandle.UseShader(null);
    }
}
