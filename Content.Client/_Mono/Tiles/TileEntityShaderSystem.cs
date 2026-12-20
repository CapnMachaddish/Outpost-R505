using System.Numerics;
using Content.Shared.Maps;
using Content.Shared._Mono.Tiles;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._Mono.Tiles;

/// <summary>
/// Applies <see cref="ContentTileDefinition.EntityShader"/> to entities standing on a tile that declares one.
/// </summary>
public sealed partial class TileEntityShaderSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private Content.Shared._WG.Liquids.WGLiquidSystem _wgWater = default!; // WOLFGATE(Liquids)
    [Dependency] private TurfSystem _turf = default!;

    private readonly Dictionary<EntityUid, (string Id, ShaderInstance Instance)> _instances = new();

    /// <summary>
    /// Shader ids already reported as missing. If this ever has a single entry, laugh at the coder who faulted that hard on their shader.
    /// Seriously, it's a single prototype ID.
    /// </summary>
    private readonly HashSet<string> _missing = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TileShaderTargetComponent, BeforePostShaderRenderEvent>(OnBeforeRender);
        SubscribeLocalEvent<TileShaderTargetComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<TileShaderTargetComponent, ComponentShutdown>(OnWaterExit); // WOLFGATE(Liquids): release transient water shaders
    }

    private void OnBeforeRender(Entity<TileShaderTargetComponent> ent, ref BeforePostShaderRenderEvent args)
    {
        // WOLFGATE(Liquids) START: identify the water pass even when clothing also has a coating
        // if (!_instances.TryGetValue(ent.Owner, out var owned) || args.Sprite.PostShader != owned.Instance)
        if (!_instances.TryGetValue(ent.Owner, out var owned) || args.Shader != owned.Instance)
        // WOLFGATE END
            return;

        var shader = owned.Instance;

        var xform = Transform(ent.Owner);

        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        var tileSize = grid.TileSize;

        var local = Vector2.Transform(_xform.GetWorldPosition(xform), _xform.GetInvWorldMatrix(gridUid));
        var tile = new Vector2i(
            (int) MathF.Floor(local.X / tileSize),
            (int) MathF.Floor(local.Y / tileSize));

        if (!_map.TryGetTile(grid, tile, out var ownTile))
            return;

        var shaderId = _turf.GetContentTileDefinition(ownTile).EntityShader;

        // Everything below is in tiles measured from the entity itself, expressed in the viewport's
        // frame. Nothing here refers to the post-shader render target: it is shared and grown to fit
        // the largest post-shaded sprite in the frame, placed on an integer pixel, and sized from
        // sprite bounds that change whenever a layer is added. Anchoring to it moves the waterline
        // when a neighbour gets outlined, when the sprite gains a typing indicator, and by a pixel or
        // so every step you take.
        var bounds = _sprite.GetLocalBounds((ent.Owner, args.Sprite));
        var center = bounds.Center;
        var world = _xform.GetWorldPosition(xform);

        // Pixels per world unit, measured off the viewport rather than assumed, so zoom is accounted
        // for. Only a scale: the frame of reference is the sprite itself, via UV.
        // WOLFGATE(Liquids) START: screen Y alone vanishes when the camera rotates a quarter turn
        // var pixelsPerUnit = MathF.Abs(
        //     args.Viewport.WorldToLocal(world + Vector2.UnitY).Y - args.Viewport.WorldToLocal(world).Y);
        var pixelsPerUnit = Vector2.Distance(
            args.Viewport.WorldToLocal(world + Vector2.UnitY), args.Viewport.WorldToLocal(world));
        // WOLFGATE END

        if (pixelsPerUnit <= 0f)
            return;

        // The tile region. Mostly for shader effects.
        var left = (Matching(grid, tile + new Vector2i(-1, 0), shaderId) ? tile.X - 1 : tile.X) * tileSize;
        var right = (Matching(grid, tile + new Vector2i(1, 0), shaderId) ? tile.X + 2 : tile.X + 1) * tileSize;
        var bottom = (Matching(grid, tile + new Vector2i(0, -1), shaderId) ? tile.Y - 1 : tile.Y) * tileSize;
        var top = (Matching(grid, tile + new Vector2i(0, 1), shaderId) ? tile.Y + 2 : tile.Y + 1) * tileSize;

        var rect = new Vector4(
            (left - local.X - center.X) / tileSize,
            (bottom - local.Y - center.Y) / tileSize,
            (right - local.X - center.X) / tileSize,
            (top - local.Y - center.Y) / tileSize);

        shader.SetParameter("TILE_RECT", rect);
        shader.SetParameter("PIXELS_PER_TILE", pixelsPerUnit * tileSize);
        shader.SetParameter("GROUND", (bounds.Bottom - center.Y) / tileSize);

        // Also allow any other system to listen to this event and tweak the incoming shader as needed.
        var ev = new TileShaderParametersEvent(shader, _turf.GetContentTileDefinition(ownTile));
        RaiseLocalEvent(ent.Owner, ref ev);
    }


    /// <summary>
    /// Whether the neighbouring tile carries the same shader.
    /// </summary>
    private bool Matching(MapGridComponent grid, Vector2i indices, string? shaderId)
    {
        if (!_map.TryGetTile(grid, indices, out var tile))
            return false;

        return _turf.GetContentTileDefinition(tile).EntityShader == shaderId;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        // This really shouldn't be an EQE but what can you do; there's a whole host of potential edge cases if it's eventbased.
        var query = EntityQueryEnumerator<TileShaderTargetComponent, SpriteComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out _, out var sprite, out var xform))
        {
            var wanted = GetTileShader(xform);
            var owned = _instances.TryGetValue(uid, out var existing) ? existing : default;

            if (owned.Instance != null && wanted != owned.Id)
            {
                Release(uid, sprite, owned.Instance);
                owned = default;
            }

            if (wanted == null)
                continue;

            if (!_proto.HasIndex<ShaderPrototype>(wanted))
            {
                if (_missing.Add(wanted))
                    Log.Error($"Tile shader '{wanted}' does not exist."); // Fix your fucking prototype

                continue;
            }

            // WOLFGATE(Liquids) START: allow water to coexist with coating and shield passes
            // if (owned.Instance != null && sprite.PostShader == owned.Instance)
            //     continue;
            // Something else already has a postshader on the entity. Not our problem!
            // if (sprite.PostShader != null && sprite.PostShader != owned.Instance)
            //     continue;
            if (owned.Instance != null && _sprite.HasPostShader(sprite, "TileEntityShader"))
                continue;
            // WOLFGATE END

            var instance = owned.Instance ?? _proto.Index<ShaderPrototype>(wanted).InstanceUnique();
            _instances[uid] = (wanted, instance);

            // WOLFGATE START: engine 291 ignores the sprite-wide RaiseShaderEvent; it is per post-shader now
            // upstream original: sprite.PostShader = instance; sprite.RaiseShaderEvent = true;
            _sprite.SetPostShader(sprite, new SpriteComponent.PostShaderArgs("TileEntityShader", instance) { RaiseShaderEvent = true });
            // WOLFGATE END
        }
    }

    private void OnTerminating(Entity<TileShaderTargetComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!_instances.Remove(ent.Owner, out var owned))
            return;

        owned.Instance.Dispose();
    }

    // WOLFGATE(Liquids) START: release the water pass when a loose object leaves the pool
    private void OnWaterExit(Entity<TileShaderTargetComponent> ent, ref ComponentShutdown args)
    {
        if (!_instances.TryGetValue(ent.Owner, out var owned))
            return;
        if (TryComp<SpriteComponent>(ent, out var sprite))
            Release(ent.Owner, sprite, owned.Instance);
        else
        {
            _instances.Remove(ent.Owner);
            owned.Instance.Dispose();
        }
    }
    // WOLFGATE END

    private void Release(EntityUid uid, SpriteComponent sprite, ShaderInstance instance)
    {
        // WOLFGATE(Liquids) START: leave other passes intact on leaving the water
        // if (sprite.PostShader == instance)
        // {
        //     sprite.PostShader = null;
        //     sprite.RaiseShaderEvent = false;
        // }
        _sprite.RemovePostShader((uid, sprite), "TileEntityShader");
        // WOLFGATE END

        _instances.Remove(uid);
        instance.Dispose();
    }

    private string? GetTileShader(TransformComponent xform)
    {
        if (xform.GridUid == null || !_turf.TryGetTileRef(xform.Coordinates, out var tileRef))
            return null;

        // WOLFGATE(Liquids) START: empty basins and dry floors leave the sprite alone
        // return _turf.GetContentTileDefinition(tileRef.Value).EntityShader;
        var tile = tileRef.Value;
        var def = _turf.GetContentTileDefinition(tile);
        if (def.WGLiquidDepth <= 0 && _wgWater.At(tile.GridUid, tile.GridIndices, tile.Tile) is { Depth: > 0, Frozen: false })
            return "MonoSubmerged";
        if (def.WGBasinDepth > 0)
            return null;
        return def.EntityShader;
        // WOLFGATE END
    }

}
