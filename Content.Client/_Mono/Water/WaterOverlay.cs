using System.Numerics;
using System.Runtime.InteropServices;
using Content.Shared.Maps;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._Mono.Water;

/// <summary>
/// Draws the animated surface for <c>FloorWater</c> tiles.
/// </summary>
public sealed partial class WaterOverlay : GridOverlay
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private readonly Content.Shared._WG.Liquids.WGLiquidSystem _wgWater; // WOLFGATE(Liquids): read surface height and tint from terrain
    private float _wgDepth; // WOLFGATE(Liquids): negative depths draw light on the seabed
    // WOLFGATE(Liquids) START: reuse the eight shoreline samples for smooth depth transitions
    private readonly Vector4[] _wgSamples = new Vector4[9];
    private Vector2i _wgCentre;
    private readonly Dictionary<Vector2i, (bool Known, Content.Shared._WG.Liquids.WGLiquidColumn Water)> _wgNeighbours = new();
    // WOLFGATE END
    private readonly TurfSystem _wgTiles; // WOLFGATE(Liquids): identify submerged terrain
    private readonly SharedMapSystem _mapSystem;
    private readonly SharedTransformSystem _xformSystem;
    private readonly EntityLookupSystem _lookup;

    private readonly ShaderInstance _shader;
    private readonly Texture _white;
    private const int MaxTilesPerBatch = 4096;

    private readonly List<DrawVertexUV2DColor> _vertices = new();
    private readonly List<ushort> _indices = new();

    /// <summary>
    /// Runtime tile id for <see cref="WaterTile"/>. Assigned by the tile definition manager at init
    /// and stable for the session, so it is resolved once on first draw.
    /// </summary>
    private ushort? _waterTileId;

    private static readonly ProtoId<ContentTileDefinition> WaterTile = "FloorWater";

    private static readonly ProtoId<ShaderPrototype> WaterShader = "MonoWater";

    public WaterOverlay()
    {
        IoCManager.InjectDependencies(this);

        _wgWater = _entManager.System<Content.Shared._WG.Liquids.WGLiquidSystem>(); // WOLFGATE(Liquids)
        _wgTiles = _entManager.System<TurfSystem>(); // WOLFGATE(Liquids)
        _mapSystem = _entManager.System<SharedMapSystem>();
        _xformSystem = _entManager.System<SharedTransformSystem>();
        _lookup = _entManager.System<EntityLookupSystem>();

        _shader = _proto.Index(WaterShader).InstanceUnique();
        _white = Texture.White;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        _waterTileId ??= _proto.Index(WaterTile).TileId;

        var grid = Grid;

        if (!_entManager.EntityExists(grid.Owner))
            return;

        var handle = args.WorldHandle;
        var tileSize = grid.Comp.TileSize;

        // WOLFGATE(Liquids): enumerate only visible chunks with water
        // var enumerator = _mapSystem.GetTilesEnumerator(grid.Owner, grid.Comp, args.WorldBounds);
        var drew = false;

        _vertices.Clear();
        _indices.Clear();
        _wgNeighbours.Clear(); // WOLFGATE(Liquids): share overlapping samples within this draw only

        // WOLFGATE(Liquids) START: clip the existing batch to the wet parts of this grid
        // while (enumerator.MoveNext(out var tileRef))
        foreach (var bounds in WgVisibleWater(grid, args.WorldBounds))
        foreach (var tileRef in _mapSystem.GetLocalTilesIntersecting(grid.Owner, grid.Comp, bounds))
        // WOLFGATE END
        {
            // WOLFGATE(Liquids) START: draw the actual column in the existing water batch
            // if (tileRef.Tile.TypeId != _waterTileId.Value)
            //     continue;
            var column = _wgWater.At(grid.Owner, tileRef.GridIndices, tileRef.Tile);
            if (column.Frozen)
            {
                _wgPoolIce.Add(tileRef);
                continue;
            }
            _wgDepth = column.Depth;
            if (_wgDepth <= 0f)
            {
                var terrain = _wgTiles.GetContentTileDefinition(tileRef);
                _wgDepth = -terrain.WGBedDepth;
                if (_wgDepth == 0f && terrain.ID != "WGBeachSand")
                    continue;
            }
            _wgCentre = tileRef.GridIndices;
            WgCollectFlora(tileRef);
            _wgSamples[4] = new Vector4(column.Tint.R, column.Tint.G, column.Tint.B, _wgDepth);
            // WOLFGATE END

            AddTile(grid, tileRef, _lookup.GetLocalBounds(tileRef, tileSize), tileSize);

            if (_vertices.Count < MaxTilesPerBatch * 4)
                continue;

            Flush(handle, grid.Owner, ref drew);
        }

        Flush(handle, grid.Owner, ref drew);

        if (_wgPoolIce.Count > 0) // WOLFGATE(Liquids): draw frozen beds even on a grid with no open water
            WgDrawPoolIce(handle, grid, ref drew); // WOLFGATE(Liquids)

        if (!drew)
            return;

        handle.UseShader(null);
        WgDrawFlora(args); // WOLFGATE(Liquids): draw plants on this grid before decks and characters
        WgDrawSeabedEntities(handle, args.WorldAABB, args.Viewport.Eye?.Rotation ?? Angle.Zero, args.Viewport); // WOLFGATE(Liquids): show loose cargo and swimmers beneath open water
        handle.SetTransform(Matrix3x2.Identity);

        RequiresFlush = true;
    }

    private void AddTile(Entity<MapGridComponent> grid, TileRef tileRef, Box2 local, ushort tileSize)
    {
        var offset = (ushort) _vertices.Count;
        // WOLFGATE(Liquids) START: light on the bottom has no shoreline foam
        // var mask = SideMask(grid, tileRef.GridIndices);
        var mask = _wgDepth < 0f ? 0f : SideMask(grid, tileRef.GridIndices);
        // Keep the low eight coast bits. Natural beaches meet the water without a raised rim.
        if (_wgDepth == 0f || _wgDepth > 0f && _wgTiles.GetContentTileDefinition(tileRef).WGSeabedTile != null)
            mask += 256f;
        // WOLFGATE END

        _vertices.Add(Vertex(local.BottomLeft, tileSize, mask));
        _vertices.Add(Vertex(local.BottomRight, tileSize, mask));
        _vertices.Add(Vertex(local.TopRight, tileSize, mask));
        _vertices.Add(Vertex(local.TopLeft, tileSize, mask));

        _indices.Add(offset);
        _indices.Add((ushort) (offset + 1));
        _indices.Add((ushort) (offset + 2));
        _indices.Add(offset);
        _indices.Add((ushort) (offset + 2));
        _indices.Add((ushort) (offset + 3));
    }

    /// <summary>
    /// Which of the tile's neighbours are something other than water.
    /// </summary>
    private float SideMask(Entity<MapGridComponent> grid, Vector2i indices)
    {
        var mask = 0f;

        if (IsCoast(grid, indices + new Vector2i(-1, 0)))
            mask += 1f;

        if (IsCoast(grid, indices + new Vector2i(1, 0)))
            mask += 2f;

        if (IsCoast(grid, indices + new Vector2i(0, -1)))
            mask += 4f;

        if (IsCoast(grid, indices + new Vector2i(0, 1)))
            mask += 8f;

        if (IsCoast(grid, indices + new Vector2i(-1, -1)))
            mask += 16f;

        if (IsCoast(grid, indices + new Vector2i(1, -1)))
            mask += 32f;

        if (IsCoast(grid, indices + new Vector2i(-1, 1)))
            mask += 64f;

        if (IsCoast(grid, indices + new Vector2i(1, 1)))
            mask += 128f;

        return mask;
    }

    /// <summary>
    /// Whether the tile at these indices is known to be something other than water. Mostly here so we arent spamming the same TryGetTile check 200 times.
    /// </summary>
    private bool IsCoast(Entity<MapGridComponent> grid, Vector2i indices)
    {
        // WOLFGATE(Liquids) START: adjoining depths share a shoreline
        // return _mapSystem.TryGetTile(grid.Comp, indices, out var tile) && tile.TypeId != _waterTileId!.Value;
        var offset = indices - _wgCentre;
        var index = 4 + offset.X + 3 * offset.Y;
        if (!_wgNeighbours.TryGetValue(indices, out var sample))
        {
            var found = _mapSystem.TryGetTile(grid.Comp, indices, out var tile);
            sample = (found, found ? _wgWater.At(grid.Owner, indices, tile) : default);
            _wgNeighbours[indices] = sample;
        }
        var (known, other) = sample;
        if (other.Frozen)
            other = default;
        // Zero depth reverses the mask so the wash reaches inland only on natural sand.
        if (_wgDepth == 0f)
        {
            if (!other.Infinite || other.Depth <= 0f)
                return false;

            _wgSamples[4] = new Vector4(other.Tint.R, other.Tint.G, other.Tint.B, 0f);
            return true;
        }

        _wgSamples[index] = other.Depth > 0f
            ? new Vector4(other.Tint.R, other.Tint.G, other.Tint.B, other.Depth)
            : _wgSamples[4];
        return known && other.Depth <= 0f;
        // WOLFGATE END
    }

    // WOLFGATE(Liquids) START: UV.y carries signed depth alongside each tile tint
    // private static DrawVertexUV2DColor Vertex(Vector2 local, ushort tileSize, float mask)
    private DrawVertexUV2DColor Vertex(Vector2 local, ushort tileSize, float mask)
    {
        // return new DrawVertexUV2DColor(local, Color.White)
        var sample = _wgSamples[4];
        if (_wgDepth > 0f)
        {
            var x = local.X > _wgCentre.X * tileSize ? 1 : -1;
            var y = local.Y > _wgCentre.Y * tileSize ? 3 : -3;
            sample = (sample + _wgSamples[4 + x] + _wgSamples[4 + y] + _wgSamples[4 + x + y]) * 0.25f;
        }
        return new DrawVertexUV2DColor(local, new Color(sample.X, sample.Y, sample.Z))
        {
            // UV = new Vector2(mask, 0f),
            UV = new Vector2(mask, sample.W),
            // WOLFGATE END
            UV2 = local / tileSize,
        };
    }

    private void Flush(DrawingHandleWorld handle, EntityUid gridUid, ref bool drew)
    {
        if (_vertices.Count == 0)
            return;

        if (!drew)
        {
            handle.SetTransform(_xformSystem.GetWorldMatrix(gridUid));
            handle.UseShader(_shader);
            drew = true;
        }

        handle.DrawPrimitives(
            DrawPrimitiveTopology.TriangleList,
            _white,
            CollectionsMarshal.AsSpan(_indices),
            CollectionsMarshal.AsSpan(_vertices)); // I have no idea how this isn't triggering a sandbox exception. I'm horrified.

        _vertices.Clear();
        _indices.Clear();
    }
}
