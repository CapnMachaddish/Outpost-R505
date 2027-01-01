using System.Numerics;
using Content.Client._WG.AiSight;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.AiSight;
using Content.Shared._WG.CCVar;
using Content.Shared.CCVar;
using Content.Shared.Pinpointer;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StationAi;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;

namespace Content.Client.Silicons.StationAi;

public sealed partial class StationAiOverlay
{
    /// <summary>How far past the screen the picture is worked out, in tiles, so that moving about doesn't ask for a new one every tile.</summary>
    private const float WgMargin = 4f;

    /// <summary>How far a camera outside the picture can see into it.</summary>
    private const float WgCameraReach = 8.5f;

    /// <summary>How long a lost camera's tiles crackle.</summary>
    private const float WgBurstTime = 0.5f;

    [Dependency] private IConfigurationManager _wgCfg = default!;

    private readonly WGAiPlanMap _wgPlan = new();
    private readonly HashSet<Entity<StationAiVisionComponent>> _wgCameras = new();
    private readonly HashSet<Entity<OccluderComponent>> _wgWalls = new();
    private readonly HashSet<EntityUid> _wgWorking = new();
    private readonly HashSet<Vector2i> _wgBefore = new();
    private readonly List<Vector2i> _wgBurst = new();
    private readonly List<Vector2> _wgHatch = new();
    private List<Entity<MapGridComponent>> _wgShips = new();
    private EntityUid _wgKeptShip;
    private Box2 _wgKept;

    /// <summary>The screen, on the ship.</summary>
    private Box2 _wgScreen;
    private int _wgSum;
    private float _wgBurstLeft;

    /// <summary>Whether the plans are drawn in place of the static.</summary>
    private bool WgPlans => _wgCfg.GetCVar(AiSightCVars.Plans);

    /// <summary>Whether a camera shows a tile of the ship on this screen.</summary>
    public bool WgShows(Vector2i tile) => _visibleTiles.Contains(tile);

    /// <summary>
    /// Keeps the picture of what the cameras see until something in it changes: a camera, a wall, a door, or the screen moving
    /// past its edge. It asks ten times a second at most, by adding up what stands there in one look.
    /// </summary>
    private void WgLook(EntityUid ship, BroadphaseComponent broadphase, MapGridComponent grid, Box2Rotated worldBounds)
    {
        var toShip = _entManager.System<SharedTransformSystem>().GetInvWorldMatrix(ship);
        _wgScreen = toShip.TransformBox(worldBounds);
        var kept = _wgKeptShip == ship && _wgKept.Encloses(_wgScreen);
        if (kept && _accumulator > 0f)
            return;

        _accumulator = _updateRate * 3f;
        var wide = worldBounds.Enlarged(WgMargin);
        if (!kept)
        {
            _wgKeptShip = ship;
            _wgKept = toShip.TransformBox(wide);
        }
        else
        {
            // The picture reaches as far as when it was made, not round the screen as it is now.
            var toWorld = _entManager.System<SharedTransformSystem>().GetWorldPositionRotation(ship);
            wide = new Box2Rotated(_wgKept.Translated(toWorld.WorldPosition), toWorld.WorldRotation, toWorld.WorldPosition);
        }

        var died = WgLostCamera();
        var sum = WgAddUp(ship, broadphase);
        if (kept && sum == _wgSum)
            return;

        _wgSum = sum;
        _wgBefore.Clear();
        _wgBefore.UnionWith(_visibleTiles);
        _visibleTiles.Clear();
        _entManager.System<StationAiVisionSystem>().GetView((ship, broadphase, grid), wide, _visibleTiles);

        if (!kept || !died || !_wgCfg.GetCVar(AiSightCVars.Dying) || _wgCfg.GetCVar(CCVars.ReducedMotion))
            return;

        _wgBurst.Clear();
        _wgBurstLeft = WgBurstTime;
        foreach (var tile in _wgBefore)
        {
            if (!_visibleTiles.Contains(tile))
                _wgBurst.Add(tile);
        }
    }

    /// <summary>Drops the picture while no camera counts, so that nothing of the old ship is drawn when one does again.</summary>
    private void WgForgetPicture()
    {
        _wgKeptShip = EntityUid.Invalid;
        _wgBurstLeft = 0f;
        _wgWorking.Clear();
        _visibleTiles.Clear();
    }

    /// <summary>Whether a camera that worked at the last look is broken, cut off or without power. One that is only out of range isn't lost.</summary>
    private bool WgLostCamera()
    {
        foreach (var camera in _wgWorking)
        {
            if (!_entManager.TryGetComponent(camera, out StationAiVisionComponent? vision) || !vision.Enabled)
                return true;
        }

        return false;
    }

    /// <summary>One number for every working camera, wall and shut door in the picture, the same as long as they are.</summary>
    private int WgAddUp(EntityUid ship, BroadphaseComponent broadphase)
    {
        var lookup = _entManager.System<EntityLookupSystem>();
        var transform = _entManager.System<SharedTransformSystem>();
        var area = _wgKept.Enlarged(WgCameraReach);
        var sum = 0;

        _wgWorking.Clear();
        _wgCameras.Clear();
        lookup.GetLocalEntitiesIntersecting(ship, area, _wgCameras, flags: LookupFlags.All | LookupFlags.Approximate);
        foreach (var camera in _wgCameras)
        {
            if (!camera.Comp.Enabled)
                continue;

            _wgWorking.Add(camera);
            var at = _entManager.GetComponent<TransformComponent>(camera).LocalPosition.Floored();
            sum = unchecked(sum + HashCode.Combine(camera.Owner, at, camera.Comp.Range, camera.Comp.Occluded));
        }

        sum = unchecked(sum + WgAddWalls(lookup, (ship, broadphase), area, Vector2.Zero));

        // The walls of a ship alongside count too, wherever it lies.
        if (_entManager.GetComponent<TransformComponent>(ship).MapID == MapId.Nullspace)
            return sum;

        var world = transform.GetWorldMatrix(ship).TransformBox(area);
        _wgShips.Clear();
        _entManager.System<SharedMapSystem>().FindGridsIntersecting(_entManager.GetComponent<TransformComponent>(ship).MapID, world, ref _wgShips, approx: true, includeMap: false);
        foreach (var other in _wgShips)
        {
            if (other.Owner == ship || !_entManager.TryGetComponent(other, out BroadphaseComponent? theirs))
                continue;

            var place = Vector2.Transform(transform.GetWorldPosition(other.Owner), transform.GetInvWorldMatrix(ship));
            sum = unchecked(sum + WgAddWalls(lookup, (other.Owner, theirs), transform.GetInvWorldMatrix(other.Owner).TransformBox(world), place));
        }

        return sum;
    }

    private int WgAddWalls(EntityLookupSystem lookup, Entity<BroadphaseComponent> ship, Box2 area, Vector2 place)
    {
        var sum = 0;
        var moved = (place * 4f).Floored();
        _wgWalls.Clear();
        lookup.GetLocalEntitiesIntersecting(ship, area, _wgWalls, _entManager.GetEntityQuery<OccluderComponent>(), LookupFlags.Static | LookupFlags.Approximate);
        foreach (var wall in _wgWalls)
        {
            if (wall.Comp.Enabled)
                sum = unchecked(sum + HashCode.Combine(wall.Owner, moved));
        }

        return sum;
    }

    /// <summary>The server's picture of this ship, if this player is its AI. A body plugged into a helm is told nothing.</summary>
    private WGAiSightSystem? WgSightOf(EntityUid ship)
    {
        if (!_entManager.HasComponent<StationAiHeldComponent>(_player.LocalEntity))
            return null;

        var sight = _entManager.System<WGAiSightSystem>();
        return _entManager.TryGetNetEntity(ship, out var net) && net == sight.Ship ? sight : null;
    }

    /// <summary>Lets the rooms machines watch show through, as people in them aren't sent.</summary>
    private void WgClearShapeTiles(DrawingHandleWorld handle, EntityUid ship)
    {
        if (WgSightOf(ship) is not { } sight)
            return;

        foreach (var chunk in sight.Chunks.Values)
        {
            if (chunk.Shape != 0 && WgOnScreen(chunk))
                WgDrawTiles(handle, chunk, chunk.Shape, Color.White, false);
        }
    }

    private bool WgOnScreen(WGAiSightChunk chunk)
    {
        const int size = WGAiSightUnits.ChunkSize;
        return _wgScreen.Intersects(Box2.FromDimensions(new Vector2(chunk.X * size, chunk.Y * size), new Vector2(size, size)));
    }

    private void WgDrawTiles(DrawingHandleWorld handle, WGAiSightChunk chunk, ulong bits, Color color, bool unseenOnly)
    {
        var origin = new Vector2i(chunk.X, chunk.Y) * WGAiSightUnits.ChunkSize;
        for (var x = 0; x < WGAiSightUnits.ChunkSize; x++)
        {
            for (var y = 0; y < WGAiSightUnits.ChunkSize; y++)
            {
                var relative = new Vector2i(x, y);
                if ((bits & WGAiSightUnits.Bit(relative)) == 0)
                    continue;

                var tile = origin + relative;
                if (!unseenOnly || !_visibleTiles.Contains(tile))
                    handle.DrawRect(Box2.FromDimensions(tile, Vector2.One), color);
            }
        }
    }

    /// <summary>Draws the deck where nothing sees. The stencil keeps it off the rest.</summary>
    private void WgDrawPlans(DrawingHandleWorld handle, EntityUid ship, Box2Rotated worldBounds)
    {
        var transform = _entManager.System<SharedTransformSystem>();
        var skin = WolfgateSkins.Get(_wgCfg.GetCVar(WolfgateCVars.UiStyle));
        handle.SetTransform(Matrix3x2.Identity);
        handle.DrawRect(worldBounds, skin.Ink);

        handle.SetTransform(transform.GetWorldMatrix(ship));
        if (_entManager.TryGetComponent(ship, out NavMapComponent? plan))
            _wgPlan.Draw(handle, ship, plan, _wgScreen, skin);

        if (WgSightOf(ship) is not { } sight)
            return;

        foreach (var chunk in sight.Chunks.Values)
        {
            if (chunk.Quiet != 0 && WgOnScreen(chunk))
                WgHatch(handle, chunk, skin.TextMuted.WithAlpha(0.4f));
        }

        foreach (var machine in sight.Machines.Values)
        {
            if (machine.Kind == WGAiMachineKind.Door)
                WgDrawDoor(handle, machine, _wgScreen, skin);
        }
    }

    /// <summary>Slanted lines over the tiles of a quiet room.</summary>
    private void WgHatch(DrawingHandleWorld handle, WGAiSightChunk chunk, Color color)
    {
        _wgHatch.Clear();
        for (var x = 0; x < WGAiSightUnits.ChunkSize; x++)
        {
            for (var y = 0; y < WGAiSightUnits.ChunkSize; y++)
            {
                if ((chunk.Quiet & WGAiSightUnits.Bit(new Vector2i(x, y))) == 0)
                    continue;

                var low = new Vector2(chunk.X * WGAiSightUnits.ChunkSize + x, chunk.Y * WGAiSightUnits.ChunkSize + y);
                _wgHatch.Add(low);
                _wgHatch.Add(low + Vector2.One);
                _wgHatch.Add(low + new Vector2(0f, 0.5f));
                _wgHatch.Add(low + new Vector2(0.5f, 1f));
                _wgHatch.Add(low + new Vector2(0.5f, 0f));
                _wgHatch.Add(low + new Vector2(1f, 0.5f));
            }
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.LineList, _wgHatch, color);
    }

    /// <summary>A shut door is a full block, an open one an empty frame, and one that doesn't answer a dim block.</summary>
    private static void WgDrawDoor(DrawingHandleWorld handle, WGAiMachine door, Box2 area, WolfgateSkin skin)
    {
        var at = new Vector2(WGAiSightUnits.Unpack(door.X), WGAiSightUnits.Unpack(door.Y));
        if (!area.Contains(at))
            return;

        var color = (door.State & WGAiMachineState.Answers) == 0 ? skin.EdgeLight
            : (door.State & WGAiMachineState.Shocked) != 0 ? skin.Danger
            : (door.State & WGAiMachineState.Bolted) != 0 ? skin.Caution
            : skin.Accent;
        handle.DrawRect(Box2.CenteredAround(at, new Vector2(0.5f, 0.5f)), color, (door.State & WGAiMachineState.Active) == 0);
    }

    /// <summary>Draws over everything else: the tint of what machines watch, the people in it, and a camera's last half second.</summary>
    private void WgDrawSight(DrawingHandleWorld handle, EntityUid ship)
    {
        handle.SetTransform(_entManager.System<SharedTransformSystem>().GetWorldMatrix(ship));
        if (WgSightOf(ship) is { } sight)
        {
            var skin = WolfgateSkins.Get(_wgCfg.GetCVar(WolfgateCVars.UiStyle));
            foreach (var chunk in sight.Chunks.Values)
            {
                if (chunk.Shape != 0 && WgOnScreen(chunk))
                    WgDrawTiles(handle, chunk, chunk.Shape, skin.Accent.WithAlpha(0.08f), true);
            }

            foreach (var shape in sight.Shapes)
            {
                var at = sight.PlaceOf(shape);
                var size = shape.Small ? 0.14f : 0.3f;
                handle.DrawCircle(at, size, skin.Caution.WithAlpha(0.85f));
                handle.DrawCircle(at, size + 0.05f, skin.Ink, false);
            }
        }

        WgDrawBurst(handle);
    }

    /// <summary>Static on the tiles of a camera that has just gone, thinning out until none is left.</summary>
    private void WgDrawBurst(DrawingHandleWorld handle)
    {
        if (_wgBurstLeft <= 0f)
            return;

        _wgBurstLeft -= (float) _timing.FrameTime.TotalSeconds;
        var left = _wgBurstLeft / WgBurstTime;
        handle.UseShader(_proto.Index(CameraStaticShader).Instance());
        foreach (var tile in _wgBurst)
        {
            // Each tile has a moment of its own to go out at, so the room breaks up instead of blinking.
            var turn = ((tile.X * 7 + tile.Y * 13) % 10 + 10) % 10 / 10f;
            if (turn < left)
                handle.DrawRect(Box2.FromDimensions(tile, Vector2.One), Color.White);
        }

        handle.UseShader(null);
    }
}
