using System.Numerics;
using Content.Client.Parallax;
using Content.Shared._WG.Rests;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Rests;

/// <summary>
/// Draws every rift in view as a small twin of the black hole, with its shader, in the colour of the rift's own light.
/// </summary>
public sealed class WGRiftOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> Shader = "WGRift";

    /// <summary>The radius of a rift's shadow, in metres: a rift takes ships within forty.</summary>
    private const float Shadow = 9.8f;

    /// <summary>How far out a rift is drawn, in shadow radii.</summary>
    private const float Reach = 4.3f;

    /// <summary>How its disk lies on the screen.</summary>
    private const float Turn = -0.42f;

    /// <summary>The black hole's own colour, which the shader recasts in the rift's light.</summary>
    private static readonly Vector3 Hole = new(1f, 0.7f, 0.42f);

    private static readonly Vector3 Violet = new(0.82f, 0.55f, 1f);

    private readonly IEntityManager _entMan;
    private readonly IPrototypeManager _protoMan;
    private readonly SharedTransformSystem _transform;

    /// <summary>One shader a rift in view: a shared one would draw every rift with the last one's inputs.</summary>
    private readonly List<ShaderInstance> _shaders = new();

    // A rift is part of the sky: under every ship and sprite, as the black hole is.
    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

    public WGRiftOverlay(IEntityManager entMan, IPrototypeManager protoMan)
    {
        ZIndex = ParallaxSystem.ParallaxZIndex + 2; // over the parallax and a pocket's sun
        _entMan = entMan;
        _protoMan = protoMan;
        _transform = entMan.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var view = args.WorldAABB;
        var size = new Vector2(Shadow * Reach * 2f, Shadow * Reach * 2f);
        var drawn = 0;

        var rifts = _entMan.EntityQueryEnumerator<WGRiftVisualsComponent, TransformComponent>();
        while (rifts.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            var at = _transform.GetWorldPosition(xform);
            var box = Box2.CenteredAround(at, size);
            if (!box.Intersects(view))
                continue;

            if (drawn == _shaders.Count)
                _shaders.Add(Make());

            var shader = _shaders[drawn++];
            shader.SetParameter("starWorldPos", at);
            shader.SetParameter("parallaxCenter", at);
            shader.SetParameter("riftLight", Tint(uid));
            // Only its own box is drawn: the shader places pixels by the rectangle it is given.
            shader.SetParameter("viewportMin", box.BottomLeft);
            shader.SetParameter("viewportSize", box.Size);
            handle.UseShader(shader);
            handle.DrawRect(box, Color.White);
        }

        handle.UseShader(null);
    }

    /// <summary>A rift's light is the colour of the pocket it opens on; the way back keeps the rift's own violet.</summary>
    private Vector3 Tint(EntityUid rift)
    {
        if (!_entMan.TryGetComponent<PointLightComponent>(rift, out var light))
            return Violet;

        var color = light.Color;
        var peak = MathF.Max(color.R, MathF.Max(color.G, color.B));
        return peak <= 0.01f ? Violet : new Vector3(color.R, color.G, color.B) / peak;
    }

    private ShaderInstance Make()
    {
        var shader = _protoMan.Index(Shader).InstanceUnique();
        shader.SetParameter("starRadius", Shadow);
        shader.SetParameter("solarRadiusFactor", 1f);
        shader.SetParameter("parallaxFactor", 1f);
        shader.SetParameter("starLuminosity", 1f);
        shader.SetParameter("starColor", Hole);
        shader.SetParameter("rotationAngle", Turn);
        shader.SetParameter("effectRadius", Reach);
        shader.SetParameter("hasBackground", false);
        shader.SetParameter("hasRings", false);
        shader.SetParameter("unmooring", 0f);
        shader.SetParameter("swell", 0f);
        return shader;
    }

    /// <summary>Drops the shaders, to be made again from the prototype when next drawn.</summary>
    public void Reset()
    {
        foreach (var shader in _shaders)
        {
            shader.Dispose();
        }

        _shaders.Clear();
    }

    protected override void DisposeBehavior()
    {
        base.DisposeBehavior();
        Reset();
    }
}
