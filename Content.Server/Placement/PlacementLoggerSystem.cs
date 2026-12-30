using Content.Server.Administration.Logs;
using Content.Shared.Database;
using Robust.Shared.Map;
using Robust.Shared.Placement;
using Robust.Shared.Player;

namespace Content.Server.Placement;

public sealed partial class PlacementLoggerSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private ITileDefinitionManager _tileDefinitionManager = default!;
    [Dependency] private ISharedPlayerManager _player = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlacementEntityEvent>(OnEntityPlacement);
        SubscribeLocalEvent<PlacementTileEvent>(OnTilePlacement);
    }

    private void OnEntityPlacement(PlacementEntityEvent ev)
    {
        _player.TryGetSessionById(ev.PlacerNetUserId, out var actor);
        var actorEntity = actor?.AttachedEntity;

        var logType = ev.PlacementEventAction switch
        {
            PlacementEventAction.Create => LogType.EntitySpawn,
            PlacementEventAction.Erase => LogType.EntityDelete,
            _ => LogType.Action
        };

        // WOLFGATE(EngineCompat) START: engine v299 raises one placement event for every entity a request touches
        // if (actorEntity != null)
        //     _adminLogger.Add(logType, LogImpact.High,
        //         $"{ToPrettyString(actorEntity.Value):actor} used placement system to {ev.PlacementEventAction.ToString().ToLower()} {ToPrettyString(ev.EditedEntity):subject} at {ev.Coordinates}");
        // else if (actor != null)
        //     _adminLogger.Add(logType, LogImpact.High,
        //         $"{actor:actor} used placement system to {ev.PlacementEventAction.ToString().ToLower()} {ToPrettyString(ev.EditedEntity):subject} at {ev.Coordinates}");
        // else
        //     _adminLogger.Add(logType, LogImpact.High,
        //         $"Placement system {ev.PlacementEventAction.ToString().ToLower()}ed {ToPrettyString(ev.EditedEntity):subject} at {ev.Coordinates}");
        var action = ev.PlacementEventAction.ToString().ToLower();
        foreach (var (entity, coordinates) in ev.Entities)
        {
            if (actorEntity != null)
                _adminLogger.Add(logType, LogImpact.High,
                    $"{ToPrettyString(actorEntity.Value):actor} used placement system to {action} {ToPrettyString(entity):subject} at {coordinates}");
            else if (actor != null)
                _adminLogger.Add(logType, LogImpact.High,
                    $"{actor:actor} used placement system to {action} {ToPrettyString(entity):subject} at {coordinates}");
            else
                _adminLogger.Add(logType, LogImpact.High,
                    $"Placement system {action}ed {ToPrettyString(entity):subject} at {coordinates}");
        }
        // WOLFGATE END
    }

    private void OnTilePlacement(PlacementTileEvent ev)
    {
        _player.TryGetSessionById(ev.PlacerNetUserId, out var actor);
        var actorEntity = actor?.AttachedEntity;

        // WOLFGATE(EngineCompat) START: engine v299 raises one tile event per request, listing each grid's cells
        // if (actorEntity != null)
        //     _adminLogger.Add(LogType.Tile, LogImpact.High,
        //         $"{ToPrettyString(actorEntity.Value):actor} used placement system to set tile {_tileDefinitionManager[ev.TileType].Name} at {ev.Coordinates}");
        // else if (actor != null)
        //     _adminLogger.Add(LogType.Tile, LogImpact.High,
        //         $"{actor} used placement system to set tile {_tileDefinitionManager[ev.TileType].Name} at {ev.Coordinates}");
        // else
        //     _adminLogger.Add(LogType.Tile, LogImpact.High,
        //         $"Placement system set tile {_tileDefinitionManager[ev.TileType].Name} at {ev.Coordinates}");
        var tileName = _tileDefinitionManager[ev.Tile.TypeId].Name;
        foreach (var (grid, createdGrid, indices) in ev.Grids)
        {
            if (indices.Count == 0)
                continue;

            var bounds = new Box2i(indices[0], indices[0]);
            foreach (var index in indices)
            {
                bounds = bounds.Union(index);
            }

            var count = indices.Count;
            var gridType = createdGrid ? "new grid" : "grid";

            if (actorEntity != null)
                _adminLogger.Add(LogType.Tile, LogImpact.High,
                    $"{ToPrettyString(actorEntity.Value):actor} used placement system to set {count} tile(s) to {tileName} between {bounds.BottomLeft} and {bounds.TopRight} on {gridType} {ToPrettyString(grid):grid}");
            else if (actor != null)
                _adminLogger.Add(LogType.Tile, LogImpact.High,
                    $"{actor} used placement system to set {count} tile(s) to {tileName} between {bounds.BottomLeft} and {bounds.TopRight} on {gridType} {ToPrettyString(grid):grid}");
            else
                _adminLogger.Add(LogType.Tile, LogImpact.High,
                    $"Placement system set {count} tile(s) to {tileName} between {bounds.BottomLeft} and {bounds.TopRight} on {gridType} {ToPrettyString(grid):grid}");
        }
        // WOLFGATE END
    }
}
