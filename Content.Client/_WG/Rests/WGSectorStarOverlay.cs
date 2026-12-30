using System.Numerics;
using Content.Client.Parallax;
using Content.Shared._FarHorizons.CCVar;
using Content.Shared._FarHorizons.StarSystem;
using Content.Shared._FarHorizons.StarSystem.Helpers;
using Content.Shared._FarHorizons.StarSystem.Prototypes;
using Content.Shared._WG.Rests;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Rests;

/// <summary>
/// Draws each pocket's star in the sector's sky, circling the black hole, with its star type's shader, while in view.
/// </summary>
public sealed class WGSectorStarOverlay : Overlay
{
    /// <summary>Only a map round a black hole has these stars.</summary>
    public const string BlackHoleShader = "WGBlackHole";

    /// <summary>How far from a star's middle its corona is drawn, in radii (past the longest of the star shaders').</summary>
    private const float CoronaReach = 3f;

    private readonly IEntityManager _entMan;
    private readonly IPrototypeManager _protoMan;
    private readonly IConfigurationManager _cfg;
    private readonly IGameTiming _timing;

    /// <summary>One shader a pocket: a shared one would draw every star with the last one's inputs.</summary>
    private readonly List<(WGSectorStarOrbit Orbit, ShaderInstance Shader, float Radius)> _stars = new();

    private bool _built;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

    public WGSectorStarOverlay(IEntityManager entMan, IPrototypeManager protoMan, IConfigurationManager cfg, IGameTiming timing)
    {
        // Over the backdrop (one under this) and under the black hole (one over), which lenses them.
        ZIndex = ParallaxSystem.ParallaxZIndex;
        _entMan = entMan;
        _protoMan = protoMan;
        _cfg = cfg;
        _timing = timing;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _cfg.GetCVar(FHCCVars.RenderStarSystem)
            && _entMan.TryGetComponent<StarSystemMapComponent>(args.MapUid, out var system)
            && system.StarSystem?.Star.Shader == BlackHoleShader;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!_entMan.TryGetComponent<StarSystemMapComponent>(args.MapUid, out var system) || system.StarSystem is not { } sector)
            return;

        if (!_built)
            Build();

        var handle = args.WorldHandle;
        var view = args.WorldAABB;
        var eye = args.Viewport.Eye?.Position.Position ?? view.Center;
        var seconds = _timing.CurTime.TotalSeconds;

        foreach (var (orbit, shader, radius) in _stars)
        {
            var at = WGSectorStars.PositionAt(orbit, sector.Star.Position, seconds);
            var reach = radius * orbit.Size * CoronaReach;
            var box = Box2.CenteredAround(WGSectorStars.SeenAt(eye, at), new Vector2(reach * 2f, reach * 2f));
            if (!box.Intersects(view))
                continue;

            shader.SetParameter("starWorldPos", at);
            shader.SetParameter("parallaxFactor", WGSectorStars.Parallax);
            shader.SetParameter("solarRadiusFactor", orbit.Size);
            shader.SetParameter("parallaxCenter", eye);
            // Drawn over the whole view, as the planet overlay does: the shader places pixels by the view's rectangle.
            shader.SetParameter("viewportMin", view.BottomLeft);
            shader.SetParameter("viewportSize", view.Size);
            handle.UseShader(shader);
            handle.DrawRect(view, Color.White);
        }

        handle.UseShader(null);
    }

    /// <summary>A shader for the star of every pocket that has an orbit.</summary>
    private void Build()
    {
        _built = true;
        foreach (var pocket in _protoMan.EnumeratePrototypes<WGPocketPrototype>())
        {
            if (pocket.Orbit is not { } orbit
                || !_protoMan.TryIndex(pocket.System, out var system)
                || !_protoMan.TryIndex(system.Star, out var type)
                || !_protoMan.TryIndex<ShaderPrototype>(type.Shader, out var proto))
                continue;

            var star = new Star(type, _protoMan);
            var shader = proto.InstanceUnique();
            shader.SetParameter("starRadius", star.Radius);
            shader.SetParameter("starColor", new Vector3(star.Color.R, star.Color.G, star.Color.B));
            shader.SetParameter("starLuminosity", star.Luminocity);
            shader.SetParameter("rotationAngle", star.Rotation);
            shader.SetParameter("hasRings", false);
            _stars.Add((orbit, shader, star.Radius));
        }
    }

    /// <summary>Drops the shaders, to be built again from the prototypes when next drawn.</summary>
    public void Reset()
    {
        foreach (var (_, shader, _) in _stars)
        {
            shader.Dispose();
        }

        _stars.Clear();
        _built = false;
    }

    protected override void DisposeBehavior()
    {
        base.DisposeBehavior();
        Reset();
    }
}
