using System.Numerics;
using Content.Shared.Mobs.Components;
using Robust.Client.ComponentTrees;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.InnateOrgans;

/// <summary>
/// The world by sonar: black, with the outlines of what a wave has passed. It draws everything again by itself, so nothing
/// underneath shows through, and stays below the field of view, so walls still hide what is behind them.
/// </summary>
public sealed partial class SonarOverlay : Overlay
{
    /// <summary>Above every other overlay that draws in the world, so that none of them shows. Progress bars go over it.</summary>
    public const int SonarZIndex = 1000;

    /// <summary>How far they can feel around them without a sound, in tiles.</summary>
    private const float Touch = 1.4f;

    private static readonly ProtoId<ShaderPrototype> Shader = "WGSonar";
    private static readonly Color Ripple = Color.FromHex("#9FE8FF");
    private static readonly Color Floor = Color.White.WithAlpha(0.2f);

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly SonarViewSystem _sonar;
    private readonly SharedMapSystem _map;
    private readonly SharedTransformSystem _transform;
    private readonly SpriteTreeSystem _tree;
    private readonly ShaderInstance _shader;

    private readonly Vector2[] _at = new Vector2[SonarViewSystem.MaxWaves];
    private readonly Vector2[] _wave = new Vector2[SonarViewSystem.MaxWaves];
    private readonly Vector2[] _power = new Vector2[SonarViewSystem.MaxWaves];
    private readonly List<(Vector2 At, float Reach)> _lit = new();
    private List<Entity<MapGridComponent>> _grids = new();
    private readonly List<Entity<SpriteComponent, TransformComponent>> _near = new();
    private readonly List<Entity<SpriteComponent, TransformComponent>> _bodies = new();
    private IRenderTexture? _thingsTarget;
    private IRenderTexture? _bodiesTarget;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV | OverlaySpace.WorldSpace;

    public SonarOverlay(SonarViewSystem sonar)
    {
        IoCManager.InjectDependencies(this);
        _sonar = sonar;
        _map = _entities.System<SharedMapSystem>();
        _transform = _entities.System<SharedTransformSystem>();
        _tree = _entities.System<SpriteTreeSystem>();
        _shader = _prototypes.Index(Shader).InstanceUnique();
        ZIndex = SonarZIndex;
    }

    protected override void DisposeBehavior()
    {
        base.DisposeBehavior();
        _thingsTarget?.Dispose();
        _bodiesTarget?.Dispose();
        _shader.Dispose();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _entities.TryGetComponent(_player.LocalEntity, out EyeComponent? eye) && args.Viewport.Eye == eye.Eye;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye || _player.LocalEntity is not { } player)
            return;

        if (args.Space == OverlaySpace.WorldSpace)
        {
            DrawRipples(args.WorldHandle, args.MapId);
            return;
        }

        var viewport = args.Viewport;
        var self = _transform.GetWorldPosition(player);
        var perTile = Vector2.Distance(viewport.WorldToLocal(self), viewport.WorldToLocal(self + Vector2.UnitX));
        if (perTile <= 0f)
            return;

        var count = GatherWaves(viewport, args.MapId, perTile, self);
        GatherSprites(args.MapId, args.WorldBounds, player);
        EnsureTargets(viewport.Size);

        var render = args.RenderHandle;
        var world = args.WorldHandle;
        var mapId = args.MapId;
        var bounds = args.WorldAABB;
        var scale = new Vector2(perTile / EyeManager.PixelsPerMeter);
        render.RenderInRenderTarget(_thingsTarget!, () =>
        {
            DrawFloor(world, viewport.GetWorldToLocalMatrix(), mapId, bounds);
            DrawSprites(render, viewport, eye, _near, scale);
        }, Color.Transparent);
        render.RenderInRenderTarget(_bodiesTarget!, () => DrawSprites(render, viewport, eye, _bodies, scale), Color.Transparent);

        _shader.SetParameter("THINGS", _thingsTarget!.Texture);
        _shader.SetParameter("BODIES", _bodiesTarget!.Texture);
        _shader.SetParameter("span", (Vector2) viewport.Size / perTile);
        _shader.SetParameter("self", ToShader(viewport, self, perTile));
        _shader.SetParameter("feel", Touch);
        _shader.SetParameter("count", count);
        _shader.SetParameter("at", _at);
        _shader.SetParameter("wave", _wave);
        _shader.SetParameter("power", _power);
        _shader.SetParameter("fall", 1f / (SonarViewSystem.Speed * SonarViewSystem.Fade));
        _shader.SetParameter("deaf", _sonar.Deaf ? 1f : 0f);
        _shader.SetParameter("motion", _sonar.Still ? 0f : 1f);
        world.UseShader(_shader);
        world.DrawRect(args.WorldBounds, Color.White);
        world.UseShader(null);
    }

    /// <summary>A place in tiles from the bottom left of the view, which is how the shader measures.</summary>
    private static Vector2 ToShader(IClydeViewport viewport, Vector2 at, float perTile)
    {
        var local = viewport.WorldToLocal(at);
        return new Vector2(local.X, viewport.Size.Y - local.Y) / perTile;
    }

    /// <summary>Fills the shader's arrays, and the circles that anything has to touch to be worth drawing.</summary>
    private int GatherWaves(IClydeViewport viewport, MapId map, float perTile, Vector2 self)
    {
        _lit.Clear();
        _lit.Add((self, Touch));
        var count = 0;
        foreach (var wave in _sonar.Waves)
        {
            var at = _transform.ToMapCoordinates(wave.At, false);
            if (at.MapId != map || count >= SonarViewSystem.MaxWaves)
                continue;

            // Reduced motion: everything in reach shows at once and fades together.
            var front = _sonar.Age(wave) * SonarViewSystem.Speed + (_sonar.Still ? wave.Reach : 0f);
            _at[count] = ToShader(viewport, at.Position, perTile);
            _wave[count] = new Vector2(front, wave.Reach);
            _power[count] = new Vector2(wave.Strength, wave.Click && !_sonar.Still ? 1f : 0f);
            count++;
            _lit.Add((at.Position, MathF.Min(front, wave.Reach)));
        }

        return count;
    }

    private bool IsLit(Vector2 at, float radius)
    {
        foreach (var (centre, reach) in _lit)
        {
            if (Vector2.DistanceSquared(centre, at) <= (reach + radius) * (reach + radius))
                return true;
        }

        return false;
    }

    /// <summary>Finds the things and the creatures to outline.</summary>
    private void GatherSprites(MapId map, Box2Rotated bounds, EntityUid player)
    {
        _near.Clear();
        _bodies.Clear();
        _tree.QueryAabb(_near, map, bounds);
        for (var i = _near.Count - 1; i >= 0; i--)
        {
            var (uid, sprite, xform) = _near[i];
            var body = uid == player || _entities.HasComponent<MobStateComponent>(uid);
            var solid = body || sprite.DrawDepth is >= (int) DrawDepth.HighFloorObjects and < (int) DrawDepth.Effects;
            if (!sprite.Visible || !solid || !IsLit(_transform.GetWorldPosition(xform), 1.5f))
            {
                _near.RemoveSwap(i);
            }
            else if (body)
            {
                _bodies.Add(_near[i]);
                _near.RemoveSwap(i);
            }
        }
    }

    private void EnsureTargets(Vector2i size)
    {
        if (_thingsTarget?.Size == size)
            return;

        _thingsTarget?.Dispose();
        _bodiesTarget?.Dispose();
        var format = new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb);
        _thingsTarget = _clyde.CreateRenderTarget(size, format, name: "wg-sonar-things");
        _bodiesTarget = _clyde.CreateRenderTarget(size, format, name: "wg-sonar-bodies");
    }

    /// <summary>The floor, faint and flat, so that its edge shows where it ends.</summary>
    private void DrawFloor(DrawingHandleWorld handle, Matrix3x2 toView, MapId map, Box2 bounds)
    {
        _grids.Clear();
        _map.FindGridsIntersecting(map, bounds, ref _grids);
        foreach (var grid in _grids)
        {
            var matrix = _transform.GetWorldMatrix(grid.Owner);
            handle.SetTransform(matrix * toView);
            var size = grid.Comp.TileSize;
            var tiles = _map.GetTilesIntersecting(grid.Owner, grid.Comp, bounds);
            while (tiles.MoveNext(out var tile))
            {
                var corner = (Vector2) tile.GridIndices * size;
                if (IsLit(Vector2.Transform(corner + new Vector2(size / 2f), matrix), size))
                    handle.DrawRect(Box2.FromDimensions(corner, new Vector2(size)), Floor);
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private void DrawSprites(IRenderHandle handle, IClydeViewport viewport, IEye eye, List<Entity<SpriteComponent, TransformComponent>> sprites, Vector2 scale)
    {
        foreach (var (uid, sprite, xform) in sprites)
        {
            var (at, rotation) = _transform.GetWorldPositionRotation(xform);
            // The angle on screen, as DrawEntity turns a sprite the wrong way for an eye that is turned.
            handle.DrawEntity(uid, viewport.WorldToLocal(at), scale, rotation + eye.Rotation, Angle.Zero, sprite: sprite, xform: xform);
        }
    }

    /// <summary>A ring for each noise, over the walls: they hear that something is there, but not what.</summary>
    private void DrawRipples(DrawingHandleWorld handle, MapId map)
    {
        foreach (var wave in _sonar.Waves)
        {
            var at = _transform.ToMapCoordinates(wave.At, false);
            var age = _sonar.Age(wave);
            const float seconds = 0.8f;
            if (wave.Click || at.MapId != map || age > seconds)
                continue;

            var spread = _sonar.Still ? 1f : age / seconds;
            var reach = wave.Reach * 0.35f * spread;
            handle.DrawCircle(at.Position, reach, Ripple.WithAlpha(0.35f * (1f - age / seconds)), false);
            handle.DrawCircle(at.Position, reach * 0.6f, Ripple.WithAlpha(0.2f * (1f - age / seconds)), false);
        }
    }
}
