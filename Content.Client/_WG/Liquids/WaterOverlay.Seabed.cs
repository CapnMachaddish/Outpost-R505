using System.Numerics;
using Content.Shared._CE.ZLevels.Core.EntitySystems;
using Content.Shared._WG.Liquids;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._Mono.Water;

public sealed partial class WaterOverlay
{
    [Dependency] private IResourceCache _wgResources = default!;
    private static readonly ProtoId<ShaderPrototype> DiverShader = "MonoSubmerged";
    private List<Entity<MapGridComponent>> _wgHulls = new();
    private Texture? _wgHull;
    private Texture? _wgRoofing;
    private readonly HashSet<EntityUid> _wgBelow = new();
    private readonly List<(Entity<SpriteComponent> Sprite, TransformComponent Xf, float Depth)> _wgVisible = new();
    private readonly Dictionary<int, SpriteComponent.PostShaderEntry[]> _wgDiverShaders = new();

    /// <summary>Draw live sprites in the surface grid pass so decks and characters naturally cover them.</summary>
    public void WgDrawSeabedEntities(DrawingHandleWorld handle, Box2 bounds, Angle eye, IClydeViewport? viewport = null)
    {
        if (!_entManager.HasComponent<MapComponent>(Grid.Owner) ||
            !_entManager.System<CESharedZLevelsSystem>().TryMapDown(Grid.Owner, out var bed) ||
            !_entManager.HasComponent<WGSwimBelowComponent>(bed.Owner) ||
            !_entManager.TryGetComponent<MapGridComponent>(bed.Owner, out var bottom))
            return;

        WgDrawHulls(handle, bounds, bed.Owner);
        var sprites = _entManager.System<SpriteSystem>();
        _wgBelow.Clear();
        _lookup.GetEntitiesIntersecting(bed.Owner, bounds, _wgBelow, LookupFlags.Uncontained | LookupFlags.Approximate);
        foreach (var uid in _wgBelow)
        {
            if (!_entManager.TryGetComponent<SpriteComponent>(uid, out var sprite) || !sprite.AddToTree ||
                !_entManager.TryGetComponent<TransformComponent>(uid, out var xf) || xf.ParentUid != bed.Owner ||
                !bounds.Contains(xf.LocalPosition) || sprites.HasPostShader(sprite, "Stealth"))
                continue;

            var cell = xf.LocalPosition.Floored();
            var depth = _wgWater.SeabedViewDepth(Grid, cell);
            if (depth > 0f && !_wgWater.SubmergedRoof(bottom, cell))
                _wgVisible.Add(((uid, sprite), xf, depth));
        }
        if (_wgVisible.Count == 0)
            return;

        _wgVisible.Sort(static (a, b) =>
        {
            var order = a.Sprite.Comp.DrawDepth.CompareTo(b.Sprite.Comp.DrawDepth);
            return order != 0 ? order : b.Xf.LocalPosition.Y.CompareTo(a.Xf.LocalPosition.Y);
        });
        var visuals = _entManager.System<Content.Client._WG.Liquids.WGLiquidVisualsSystem>();
        var old = handle.Modulate;
        var pixels = viewport == null ? EyeManager.PixelsPerMeter :
            Vector2.Distance(viewport.WorldToLocal(Vector2.UnitY), viewport.WorldToLocal(Vector2.Zero));
        foreach (var (sprite, xf, depth) in _wgVisible)
        {
            var visibility = Math.Clamp(1f - depth * 0.075f, 0.38f, 0.92f);
            var clarity = visibility;
            var position = xf.LocalPosition;
            var falling = visuals.Descending(sprite.Owner);
            if (falling > 0f)
            {
                position += (-eye).RotateVec(Vector2.UnitY) * (0.18f * falling * falling);
                clarity += (1f - clarity) * falling;
            }
            var tint = new Color(0.52f + 0.38f * clarity, 0.9f, 1f, clarity);
            if (_entManager.TryGetComponent<PointLightComponent>(sprite.Owner, out var light) && light.AddToTree)
            {
                // RenderSprite leaves its last layer transform on the drawing handle.
                handle.SetTransform(Matrix3x2.Identity);
                var radius = Math.Clamp(light.Radius * 0.18f, 0.18f, 1.15f);
                var glow = light.Color;
                for (var i = 1; i <= 6; i++)
                    handle.DrawCircle(position, radius * i / 6f, glow.WithAlpha(0.08f * clarity));
                tint = Color.White.WithAlpha(0.66f + clarity * 0.32f);
            }

            // Composite clothing and hands first. Fading individual layers shows the body through the suit.
            if (_entManager.HasComponent<InventoryComponent>(sprite.Owner) &&
                _mapSystem.TryGetTile(Grid.Comp, xf.LocalPosition.Floored(), out var tile))
            {
                sprites.RenderSprite(sprite, handle, eye, xf.LocalRotation, position, WgDiverPass(tile, visibility, pixels));
                continue;
            }

            handle.Modulate = old * tint;
            sprites.RenderSprite(sprite, handle, eye, xf.LocalRotation, position);
            handle.Modulate = old;
        }
        _wgVisible.Clear();
    }

    /// <summary>One full-immersion pass per ocean tile type, independent of the diver's own view.</summary>
    private SpriteComponent.PostShaderEntry[] WgDiverPass(Tile tile, float clarity, float pixels)
    {
        if (!_wgDiverShaders.TryGetValue(tile.TypeId, out var passes))
        {
            var shader = _proto.Index(DiverShader).InstanceUnique();
            // Put the waterline and tile edges outside the sprite, including oversized equipment.
            shader.SetParameter("TILE_RECT", new Vector4(-32f, -32f, 32f, 32f));
            shader.SetParameter("GROUND", 0f);
            shader.SetParameter("SUBMERGE_HEIGHT", 32f);
            shader.SetParameter("TINT", _wgTiles.GetContentTileDefinition(tile).WGWaterColor);
            shader.SetParameter("TINT_STRENGTH", 0.48f);
            shader.SetParameter("SUBMERGED_ALPHA", clarity);
            shader.SetParameter("WAVE_AMPLITUDE", 0.017f);
            passes = new[] { new SpriteComponent.PostShaderEntry("WGSeabedDiver", shader) };
            _wgDiverShaders.Add(tile.TypeId, passes);
        }

        passes[0].Shader.SetParameter("PIXELS_PER_TILE", MathF.Max(1f, pixels));
        return passes;
    }

    protected override void DisposeBehavior()
    {
        foreach (var passes in _wgDiverShaders.Values)
            passes[0].Shader.Dispose();
        _wgDiverShaders.Clear();
        base.DisposeBehavior();
    }

    /// <summary>Draw seabed buildings and separate hulls through open water, clipped to the viewport.</summary>
    private void WgDrawHulls(DrawingHandleWorld handle, Box2 bounds, EntityUid bed)
    {
        _wgHulls.Clear();
        var map = _entManager.GetComponent<TransformComponent>(bed).MapID;
        _mapSystem.FindGridsIntersecting(map, bounds, ref _wgHulls, approx: true, includeMap: true);
        if (_wgHulls.Count == 0)
            return;

        foreach (var grid in _wgHulls)
        {
            var roof = grid.Owner == bed
                ? _wgRoofing ??= _wgResources.GetResource<TextureResource>("/Textures/Tiles/plating.png").Texture
                : _wgHull ??= _wgResources.GetResource<TextureResource>("/Textures/Tiles/hull.png").Texture;
            var matrix = _xformSystem.GetWorldMatrix(grid.Owner);
            var size = grid.Comp.TileSize;
            handle.SetTransform(matrix);
            var tiles = _mapSystem.GetTilesIntersecting(grid, grid.Comp, bounds, ignoreEmpty: true);
            while (tiles.MoveNext(out var tile))
            {
                if (!_wgWater.SubmergedRoof(tile.Tile))
                    continue;

                var at = tile.GridIndices;
                var box = new Box2(at * size, (at + Vector2i.One) * size);
                var cell = Vector2.Transform(box.Center, matrix).Floored();
                var depth = _wgWater.SeabedViewDepth(Grid, cell);
                if (depth <= 0f)
                    continue;

                var clarity = Math.Clamp(1f - 0.075f * depth, 0.38f, 0.92f);
                var shade = new Color(0.52f + 0.38f * clarity, 0.9f, 1f, clarity);
                handle.DrawTextureRect(roof, box, shade);

                // Keep a narrow shaded rim at the hull edge and around breaches.
                var rim = new Color(0.04f, 0.15f, 0.22f, clarity);
                const float edge = 0.12f;
                if (Open(at + Vector2i.Left))
                    handle.DrawRect(new Box2(box.Left, box.Bottom, box.Left + edge, box.Top), rim);
                if (Open(at + Vector2i.Right))
                    handle.DrawRect(new Box2(box.Right - edge, box.Bottom, box.Right, box.Top), rim);
                if (Open(at + Vector2i.Down))
                    handle.DrawRect(new Box2(box.Left, box.Bottom, box.Right, box.Bottom + edge), rim);
                if (Open(at + Vector2i.Up))
                    handle.DrawRect(new Box2(box.Left, box.Top - edge, box.Right, box.Top), rim);
            }

            bool Open(Vector2i at) => !_wgWater.SubmergedRoof(grid.Comp, at);
        }
        handle.SetTransform(Matrix3x2.Identity);
    }
}
