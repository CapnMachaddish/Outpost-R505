using System.Numerics;
using Content.Client.Graphics;
using Content.Shared.Silicons.StationAi;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.Silicons.StationAi;

public sealed partial class StationAiOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> CameraStaticShader = "CameraStatic";
    private static readonly ProtoId<ShaderPrototype> StencilMaskShader = "StencilMask";
    private static readonly ProtoId<ShaderPrototype> StencilDrawShader = "StencilDraw";

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    private readonly HashSet<Vector2i> _visibleTiles = new();

    private readonly OverlayResourceCache<CachedResources> _resources = new();

    private float _updateRate = 1f / 30f;
    private float _accumulator;

    public StationAiOverlay()
    {
        IoCManager.InjectDependencies(this);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var res = _resources.GetForViewport(args.Viewport, static _ => new CachedResources());

        if (res.StencilTexture?.Texture.Size != args.Viewport.Size)
        {
            res.StaticTexture?.Dispose();
            res.StencilTexture?.Dispose();
            res.StencilTexture = _clyde.CreateRenderTarget(args.Viewport.Size, new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb), name: "station-ai-stencil");
            res.StaticTexture = _clyde.CreateRenderTarget(args.Viewport.Size,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb),
                name: "station-ai-static");
        }

        var worldHandle = args.WorldHandle;

        var worldBounds = args.WorldBounds;

        var playerEnt = _player.LocalEntity;
        _entManager.TryGetComponent(playerEnt, out TransformComponent? playerXform);
        var gridUid = playerXform?.GridUid ?? EntityUid.Invalid;
        _entManager.TryGetComponent(gridUid, out MapGridComponent? grid);
        _entManager.TryGetComponent(gridUid, out BroadphaseComponent? broadphase);

        // WOLFGATE(Cyborgs) START: an AI looking out of its core has none of the ship's cameras
        if (WgFromCore)
            grid = null;
        // WOLFGATE END

        var invMatrix = args.Viewport.GetWorldToLocalMatrix();
        _accumulator -= (float) _timing.FrameTime.TotalSeconds;

        if (grid != null && broadphase != null)
        {
            var lookups = _entManager.System<EntityLookupSystem>();
            var xforms = _entManager.System<SharedTransformSystem>();

            // WOLFGATE(AiSight) START: the picture is kept until something in it changes
            // if (_accumulator <= 0f)
            // {
            //     _accumulator = MathF.Max(0f, _accumulator + _updateRate);
            //     _visibleTiles.Clear();
            //     _entManager.System<StationAiVisionSystem>().GetView((gridUid, broadphase, grid), worldBounds, _visibleTiles);
            // }
            WgLook(gridUid, broadphase, grid, worldBounds);
            // WOLFGATE END

            var gridMatrix = xforms.GetWorldMatrix(gridUid);
            var matty =  Matrix3x2.Multiply(gridMatrix, invMatrix);

            // Draw visible tiles to stencil
            worldHandle.RenderInRenderTarget(res.StencilTexture!, () =>
            {
                worldHandle.SetTransform(matty);

                foreach (var tile in _visibleTiles)
                {
                    var aabb = lookups.GetLocalBounds(tile, grid.TileSize);
                    worldHandle.DrawRect(aabb, Color.White);
                }

                WgClearShapeTiles(worldHandle, gridUid); // WOLFGATE(AiSight): what the ship's machines watch shows too
            },
            Color.Transparent);

            // Once this is gucci optimise rendering.
            if (!WgPlans) // WOLFGATE(AiSight): the ship's plans are drawn instead, straight to the screen
            worldHandle.RenderInRenderTarget(res.StaticTexture!,
            () =>
            {
                worldHandle.SetTransform(invMatrix);
                var shader = _proto.Index(CameraStaticShader).Instance();
                worldHandle.UseShader(shader);
                worldHandle.DrawRect(worldBounds, Color.White);
            },
            Color.Black);
        }
        // Not on a grid
        else
        {
            WgForgetPicture(); // WOLFGATE(AiSight): no camera counts here

            // WOLFGATE(Cyborgs) START: off a grid this was a black screen; now it is what is near the core, with static round it
            worldHandle.RenderInRenderTarget(res.StencilTexture!, () =>
            {
                if (WgNearSight is not { } near)
                    return;

                worldHandle.SetTransform(invMatrix);
                worldHandle.DrawCircle(near.Position, near.Radius, Color.White);
            },
            Color.Transparent);

            worldHandle.RenderInRenderTarget(res.StaticTexture!,
            () =>
            {
                if (WgPlans) // WOLFGATE(AiSight): with the plans on there is no static, only the dark
                    return;

                worldHandle.SetTransform(invMatrix);
                worldHandle.UseShader(_proto.Index(CameraStaticShader).Instance());
                worldHandle.DrawRect(worldBounds, Color.White);
            }, Color.Black);
            // WOLFGATE END
        }

        // Use the lighting as a mask
        worldHandle.UseShader(_proto.Index(StencilMaskShader).Instance());
        worldHandle.DrawTextureRect(res.StencilTexture!.Texture, worldBounds);

        // Draw the static
        worldHandle.UseShader(_proto.Index(StencilDrawShader).Instance());
        // WOLFGATE(AiSight) START: the ship's plans in place of the static
        if (WgPlans && grid != null && broadphase != null)
            WgDrawPlans(worldHandle, gridUid, worldBounds);
        else
        // WOLFGATE END
        worldHandle.DrawTextureRect(res.StaticTexture!.Texture, worldBounds);

        // WOLFGATE(AiSight) START: people machines see, and a camera's last half second
        worldHandle.UseShader(null);
        if (grid != null && broadphase != null)
            WgDrawSight(worldHandle, gridUid);
        // WOLFGATE END

        worldHandle.SetTransform(Matrix3x2.Identity);
        worldHandle.UseShader(null);

    }

    protected override void DisposeBehavior()
    {
        _resources.Dispose();

        base.DisposeBehavior();
    }

    private sealed class CachedResources : IDisposable
    {
        public IRenderTexture? StaticTexture;
        public IRenderTexture? StencilTexture;

        public void Dispose()
        {
            StaticTexture?.Dispose();
            StencilTexture?.Dispose();
        }
    }
}
