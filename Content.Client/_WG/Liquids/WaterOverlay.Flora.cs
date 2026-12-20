using Content.Shared._WG.Liquids;
using System.Numerics;
using Content.Client._WG.Liquids;
using Content.Client._WG.GroundCover;
using Content.Shared._WG.GroundCover;
using Robust.Shared.Map.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.Client._Mono.Water;

public sealed partial class WaterOverlay
{
    [Dependency] private IOverlayManager _wgOverlays = default!;
    private WGLiquidNetworkSystem? _wgSurfaces;
    private readonly List<Box2> _wgWetBounds = new();

    /// <summary>Clip wet chunks to the local viewport so dry stations skip the per-tile water pass.</summary>
    private List<Box2> WgVisibleWater(Entity<MapGridComponent> grid, Box2Rotated world)
    {
        _wgWetBounds.Clear();
        var rain = _entManager.HasComponent<MapComponent>(grid.Owner) &&
                   _wgOverlays.TryGetOverlay<WGGroundCoverOverlay>(out var cover) ? cover.GetRain(grid.Owner) : 0f;
        _shader.SetParameter("WG_RAIN", rain);
        _wgSurfaces ??= _entManager.System<WGLiquidNetworkSystem>();
        var local = _xformSystem.GetInvWorldMatrix(grid.Owner).TransformBox(world);
        // Planet maps have no grid fixtures, so their collision bounds can be empty.
        var bounds = _entManager.HasComponent<MapComponent>(grid.Owner) ? local : local.Intersect(grid.Comp.LocalAABB);
        var min = bounds.BottomLeft;
        var max = bounds.TopRight;
        if (min.X >= max.X || min.Y >= max.Y)
            return _wgWetBounds;
        var first = WGSnowCover.ChunkOf(min.Floored());
        var last = WGSnowCover.ChunkOf(max.Floored());
        for (var x = first.X; x <= last.X; x++)
        for (var y = first.Y; y <= last.Y; y++)
        {
            var index = new Vector2i(x, y);
            var point = (Vector2) index * WGSnowCover.ChunkSize;
            if (point.X >= max.X || point.Y >= max.Y || !_wgSurfaces.HasSurface(grid, index))
                continue;
            _wgWetBounds.Add(new Box2(Vector2.Max(point, min), Vector2.Min(point + new Vector2(WGSnowCover.ChunkSize), max)));
        }
        return _wgWetBounds;
    }

    private readonly List<TileRef> _wgPoolIce = new();
    private Texture? _wgIceSheet;

    /// <summary>Draw the existing ice variants over the original floor until the pool thaws.</summary>
    private void WgDrawPoolIce(DrawingHandleWorld handle, Entity<MapGridComponent> grid, ref bool drew)
    {
        if (!drew)
            handle.SetTransform(_xformSystem.GetWorldMatrix(grid.Owner));
        handle.UseShader(null);
        drew = true;
        _wgIceSheet ??= _wgResources.GetResource<TextureResource>("/Textures/_WG/Resprites/Wizden/Tiles/Ice/ice.png").Texture;
        var size = _wgIceSheet.Height;
        foreach (var tile in _wgPoolIce)
        {
            var at = tile.GridIndices;
            var variant = (at.X * 17 ^ at.Y * 31 ^ at.X >> 2) & 3;
            var region = UIBox2.FromDimensions(new Vector2(variant * size, 0), new Vector2(size));
            handle.DrawTextureRectRegion(_wgIceSheet, _lookup.GetLocalBounds(tile, grid.Comp.TileSize), Color.White, region);
        }
        _wgPoolIce.Clear();
    }

    private static readonly ResPath Flora = new("/Textures/_WG/DecorImport/Objects/Decoration/Flora/flora_water_plants.rsi");
    private readonly List<(Box2 Bounds, Texture Sprite, Color Tint)> _wgFlora = new();
    private static readonly ResPath BedArt = new("/Textures/_WG/Liquids/seabed.rsi");
    private readonly Dictionary<string, Texture> _bedSprites = new();

    /// <summary>Identical local coordinates select the same colony above and below the waterline.</summary>
    private void WgCollectFlora(TileRef tile)
    {
        if (_wgDepth == 0f)
            return;
        var def = _wgTiles.GetContentTileDefinition(tile);
        var bed = def.WGSeabedTile?.Id ?? def.ID;
        var at = tile.GridIndices;
        var state = WGSeabed.Select(bed, at, out var seed);
        if (state == null || _entManager.TryGetComponent<WGHarvestedBedComponent>(tile.GridUid, out var bedState) &&
            bedState.Picked.Contains(at))
            return;

        if (!_bedSprites.TryGetValue(state, out var sprite))
        {
            var path = state is "coral" or "seaweed1" or "longseaweed" ? Flora : BedArt;
            sprite = _entManager.System<SpriteSystem>().Frame0(new SpriteSpecifier.Rsi(path, state));
            _bedSprites.Add(state, sprite);
        }

        var jitter = new Vector2((seed >> 13) & 15, (seed >> 17) & 15) / 32f;
        var centre = (Vector2) at + new Vector2(0.27f) + jitter;
        var size = 0.65f + ((seed >> 21) & 7) * 0.06f;
        var opacity = _wgDepth < 0f ? 0.92f : Math.Clamp(0.72f - _wgDepth * 0.1f, 0.16f, 0.66f);
        var tint = new Color(0.76f + ((seed >> 24) & 7) * 0.034f, 0.94f, 1f, opacity);
        _wgFlora.Add((Box2.CenteredAround(centre, new Vector2(size)), sprite, tint));
    }

    /// <summary>Reuse the water pass's visible tiles and grid transform.</summary>
    private void WgDrawFlora(in OverlayDrawArgs args)
    {
        if (_wgFlora.Count == 0)
            return;

        var upright = -(args.Viewport.Eye?.Rotation ?? Angle.Zero) - _xformSystem.GetWorldRotation(Grid.Owner);
        foreach (var plant in _wgFlora)
        {
            var bounds = new Box2Rotated(plant.Bounds, upright, plant.Bounds.Center);
            args.WorldHandle.DrawTextureRect(plant.Sprite, bounds, plant.Tint);
        }
        _wgFlora.Clear();
    }
}
