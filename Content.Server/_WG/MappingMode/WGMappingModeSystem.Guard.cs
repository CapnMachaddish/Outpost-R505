using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Server._WG.MappingTools;
using Content.Server.Decals;
using Content.Shared._WG.MappingMode;
using Content.Shared._WG.MappingTools;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Decals;
using Content.Shared._Mono.Pvs;
using Robust.Server.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Placement;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.MappingMode;

public sealed partial class WGMappingModeSystem
{
    [Dependency] private PvsOverrideSystem _pvsOverride = default!;

    /// <summary>
    /// The tile each cell held before its latest change this tick, so the placement event right after the engine's
    /// own change can revert it. Cleared every tick and after each placement event.
    /// </summary>
    private readonly Dictionary<(EntityUid Grid, Vector2i Cell), Tile> _tileChanges = new();

    private void InitializeGuard()
    {
        SubscribeLocalEvent<PlacementEntityEvent>(OnPlacementEntity);
        SubscribeLocalEvent<PlacementTileEvent>(OnPlacementTile);
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
        SubscribeLocalEvent<WGMappingEditedEvent>(OnEdited);
        SubscribeLocalEvent<GlobalPvsComponent, ComponentStartup>(OnGlobalPvsStartup);
        SubscribeNetworkEvent<RequestDecalPlacementEvent>(OnDecalPlacement,
            after: [typeof(MappingToolsSystem)], before: [typeof(DecalSystem)]);
        SubscribeNetworkEvent<RequestDecalRemovalEvent>(OnDecalRemoval,
            after: [typeof(MappingToolsSystem)], before: [typeof(DecalSystem)]);
    }

    /// <summary>
    /// Map markers that every client sees wherever it is (radar edge markers, biome sources) are normal ship content,
    /// so they aren't denied; on a paused map in mapping mode they lose that override, so mappers can't push entities
    /// to everyone. A real round adds it back when the saved map loads.
    /// </summary>
    private void OnGlobalPvsStartup(Entity<GlobalPvsComponent> ent, ref ComponentStartup args)
    {
        if (Enabled && Transform(ent).MapUid is { } map && MetaData(map).EntityPaused)
            _pvsOverride.RemoveGlobalOverride(ent);
    }

    /// <summary>Marks the session a map belongs to as changed since its last save.</summary>
    private void MarkDirty(EntityUid? map)
    {
        if (map is { } uid && TryGetSessionOfMap(uid, out var session))
            MarkDirty(session);
    }

    private void MarkDirty(WGMappingSession session)
    {
        if (session.Dirty)
            return;

        session.Dirty = true;
        SendState(session);
    }

    private void OnEdited(WGMappingEditedEvent ev)
    {
        if (!TryGetSessionOfMap(ev.Map, out var session))
            return;

        MarkDirty(session);
        session.CountedAt = TimeSpan.Zero;
    }

    private void OnTileChanged(ref TileChangedEvent ev)
    {
        if (!Enabled || ev.Changes.Length == 0)
            return;

        foreach (var change in ev.Changes)
        {
            _tileChanges[(ev.Entity.Owner, change.GridIndices)] = change.OldTile;
        }

        MarkDirty(Transform(ev.Entity).MapUid);
    }

    /// <summary>
    /// Backstop for created entities: one a mapper placed off their session's maps goes. Erasures can't be undone
    /// here, as the engine deletes on the next line; the placement gate refuses them first.
    /// </summary>
    private void OnPlacementEntity(PlacementEntityEvent ev)
    {
        if (!Enabled || !_players.TryGetSessionById(ev.PlacerNetUserId, out var player))
            return;

        var admin = IsAdminMapper(player);
        foreach (var (entity, _) in ev.Entities)
        {
            if (TerminatingOrDeleted(entity))
                continue;

            var map = Transform(entity).MapUid;
            if (ev.PlacementEventAction == PlacementEventAction.Create && !admin &&
                (map is not { } mapUid || !CanEdit(player, mapUid)))
            {
                Log.Warning($"Deleted {ToPrettyString(entity)}, placed by {player} off their session's maps");
                QueueDel(entity);
                continue;
            }

            if (map is { } edited && TryGetSessionOfMap(edited, out var session))
            {
                MarkDirty(session);
                if (ev.PlacementEventAction == PlacementEventAction.Erase)
                    session.CountedAt = TimeSpan.Zero;
            }
        }
    }

    /// <summary>
    /// Backstop for tiles: tiles a mapper laid off their session's maps are put back, and a grid the placement made
    /// past the session's grid cap goes. Only cells this placement changed are touched: the engine lists every cell it
    /// was asked to set, changed or not.
    /// </summary>
    private void OnPlacementTile(PlacementTileEvent ev)
    {
        if (!Enabled ||
            !_players.TryGetSessionById(ev.PlacerNetUserId, out var player) ||
            IsAdminMapper(player))
        {
            _tileChanges.Clear();
            return;
        }

        var reverts = new List<(Vector2i, Tile)>();
        foreach (var (gridUid, createdGrid, indices) in ev.Grids)
        {
            if (!TryComp(gridUid, out MapGridComponent? grid))
                continue;

            var map = Transform(gridUid).MapUid;
            if (map is not { } mapUid || !CanEdit(player, mapUid))
            {
                reverts.Clear();
                foreach (var cell in indices)
                {
                    if (_tileChanges.TryGetValue((gridUid, cell), out var old))
                        reverts.Add((cell, old));
                }

                if (reverts.Count == 0)
                    continue;

                Log.Warning($"Reverted {reverts.Count} tile(s) laid by {player} on {ToPrettyString(gridUid)}, off their session's maps");
                _map.SetTiles(gridUid, grid, reverts);
                continue;
            }

            if (!createdGrid || !TryGetSessionOfMap(mapUid, out var session))
                continue;

            var cap = GridCap(session);
            if (CountGrids(session) > cap)
            {
                Log.Info($"Deleted {ToPrettyString(gridUid)}, a grid {player} made past their session's cap");
                MoveRidersOff(gridUid);
                QueueDel(gridUid);
                Refuse(player, "wg-mapping-mode-limit-grids", ("max", cap));
            }
        }

        _tileChanges.Clear();
    }

    /// <summary>
    /// Lays a mapper's decal on their session's map. The decal system itself only does it for Spawn admins, so
    /// nothing is placed twice.
    /// </summary>
    private void OnDecalPlacement(RequestDecalPlacementEvent ev, EntitySessionEventArgs args)
    {
        var player = args.SenderSession;
        if (!TryGetDecalTarget(player, ev.Coordinates, out var session, out var coords, out var grid))
            return;

        var decal = ev.Decal;
        var cell = MappingToolsMath.CellOf(decal.Coordinates + new Vector2(0.5f));
        var centre = Vector2.Transform(decal.Coordinates + new Vector2(0.5f), _transform.GetWorldMatrix(grid));
        if (!InBounds(centre))
        {
            Refuse(player, "wg-mapping-mode-limit-area", ("size", MapSize));
            return;
        }

        var maxPerTile = _cfg.GetCVar(WGMappingModeCVars.MaxDecalsPerTile);
        if (DecalsOnTile(grid, cell) >= maxPerTile)
        {
            Refuse(player, "wg-mapping-mode-limit-decals-per-tile", ("max", maxPerTile));
            return;
        }

        if (!_decals.TryAddDecal(decal, coords, out _))
            return;

        _adminLog.Add(LogType.CrayonDraw, LogImpact.Low,
            $"{player:player} drew a {decal.Color} {decal.Id} at {ev.Coordinates} while mapping");
        MarkDirty(session);
    }

    /// <summary>Removes a mapper's decals the way the decal system does for admins.</summary>
    private void OnDecalRemoval(RequestDecalRemovalEvent ev, EntitySessionEventArgs args)
    {
        var player = args.SenderSession;
        if (!TryGetDecalTarget(player, ev.Coordinates, out var session, out _, out var grid))
            return;

        foreach (var (id, decal) in _decals.GetDecalsInRange(grid, ev.Coordinates.Position))
        {
            _adminLog.Add(LogType.CrayonDraw, LogImpact.Low,
                $"{player:player} removed a {decal.Color} {decal.Id} at {ev.Coordinates} while mapping");
            _decals.RemoveDecal(grid, id);
        }

        MarkDirty(session);
    }

    /// <summary>
    /// The grid a mapper's decal request works on, if they are a present member, not a Spawn admin, within their
    /// edit rate, and on their session's map.
    /// </summary>
    private bool TryGetDecalTarget(
        ICommonSession player,
        NetCoordinates netCoords,
        [NotNullWhen(true)] out WGMappingSession? session,
        out EntityCoordinates coords,
        out EntityUid grid)
    {
        session = null;
        coords = default;
        grid = default;

        if (!Enabled ||
            _admin.HasAdminFlag(player, AdminFlags.Spawn) ||
            !TryGetPresent(player, out var present) ||
            !TryThrottle(_editThrottle, player, "decal"))
        {
            return false;
        }

        if (IsTesting(player))
        {
            Refuse(player, "wg-mapping-test-no-edit");
            return false;
        }

        coords = GetCoordinates(netCoords);
        if (!coords.IsValid(EntityManager) ||
            _transform.GetMap(coords) is not { } map ||
            !IsSessionMap(map, present))
        {
            Log.Info($"Dropped a decal request from {player} at {netCoords}, off their session's maps");
            Refuse(player, "wg-mapping-mode-not-your-map");
            return false;
        }

        if (_transform.GetGrid(coords) is not { } gridUid || !HasComp<MapGridComponent>(gridUid))
            return false;

        session = present;
        grid = gridUid;
        return true;
    }
}
