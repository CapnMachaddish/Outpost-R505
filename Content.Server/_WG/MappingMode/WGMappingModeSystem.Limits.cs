using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server._WG.MappingTools;
using Content.Shared._WG.MappingMode;
using Content.Shared._WG.MappingTools;
using Content.Server.Chat;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Singularity.Components;
using Content.Server.Spawners.Components;
using Content.Server.StationEvents.Components;
using Content.Server.Warps;
using Content.Shared.GameTicking.Components;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.Points;
using Content.Shared.Radio.Components;
using Content.Shared.Singularity.Components;
using Content.Shared._FarHorizons.StarSystem;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Placement;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.MappingMode;

public sealed partial class WGMappingModeSystem
{
    private readonly WGMappingThrottle<NetUserId> _editThrottle = new(60, 60);
    private readonly WGMappingThrottle<NetUserId> _toolsThrottle = new(10, 10);
    private readonly WGMappingThrottle<NetUserId> _joinThrottle = new(1 / 3.0, 1);
    private readonly WGMappingThrottle<NetUserId> _kickThrottle = new(1, 3);
    private readonly WGMappingThrottle<NetUserId> _listThrottle = new(2, 2);
    private readonly WGMappingThrottle<NetUserId> _pickThrottle = new(1 / 5.0, 1);
    private readonly WGMappingThrottle<NetUserId> _previewThrottle = new(2, 3);
    private readonly WGMappingThrottle<NetUserId> _confirmThrottle = new(1, 1);

    /// <summary>How long a counted entity total is trusted before it is counted again.</summary>
    private static readonly TimeSpan CountLifetime = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Components that reach past the session or its paused map: global PVS overrides, server-wide announcements,
    /// roles, rules and events, singularity behaviour. Nothing carrying one goes onto a mapper's map. Some more are
    /// denied only with certain data; see <see cref="DeniesComponent"/>.
    /// </summary>
    private readonly HashSet<string> _deniedComponents = new();

    private readonly List<Type> _deniedTypes = new();

    /// <summary>How deep a chain of spawn-on-despawn prototypes is followed before it counts as denied.</summary>
    private const int MaxSpawnChain = 4;

    private void InitializeLimits()
    {
        _deniedComponents.Add(_factory.GetComponentName<SingularityDistortionComponent>());
        _deniedComponents.Add(_factory.GetComponentName<PointManagerComponent>());
        _deniedComponents.Add(_factory.GetComponentName<GameRuleComponent>());
        _deniedComponents.Add(_factory.GetComponentName<StarSystemMapComponent>());
        _deniedComponents.Add(_factory.GetComponentName<SingularityComponent>());
        _deniedComponents.Add(_factory.GetComponentName<EventHorizonComponent>());
        _deniedComponents.Add(_factory.GetComponentName<GravityWellComponent>());
        _deniedComponents.Add(_factory.GetComponentName<AnnounceOnSpawnComponent>());
        _deniedComponents.Add(_factory.GetComponentName<GhostRoleComponent>());
        _deniedComponents.Add(_factory.GetComponentName<GhostRoleMobSpawnerComponent>());
        _deniedComponents.Add(_factory.GetComponentName<StationEventComponent>());
        foreach (var name in _deniedComponents)
        {
            _deniedTypes.Add(_factory.GetRegistration(name).Type);
        }

        Subs.CVar(_cfg, WGMappingModeCVars.MaxEditsPerSecond, rate =>
        {
            _editThrottle.Rate = Math.Max(1, rate);
            _editThrottle.Burst = Math.Max(1, rate);
        }, true);
    }

    private bool TryThrottle(WGMappingThrottle<NetUserId> throttle, ICommonSession player, string what)
    {
        if (throttle.TryTake(player.UserId, _timing.CurTime))
            return true;

        Log.Debug($"Dropped a {what} request from {player}: too many");
        return false;
    }

    /// <summary>Side of the square every tile must lie in, in tiles.</summary>
    public int MapSize => Math.Clamp(_cfg.GetCVar(WGMappingModeCVars.MapSize), 64, 512);

    /// <summary>Whether a map position lies on a tile inside the map area.</summary>
    private bool InBounds(Vector2 position)
    {
        var half = MapSize / 2;
        var x = (int) MathF.Floor(position.X);
        var y = (int) MathF.Floor(position.Y);
        return x >= -half && x < half && y >= -half && y < half;
    }

    /// <summary>Whether a box in map coordinates lies inside the map area.</summary>
    private bool InBounds(Box2 box)
    {
        const float epsilon = 0.01f;
        var half = MapSize / 2f + epsilon;
        return box.Left >= -half && box.Bottom >= -half && box.Right <= half && box.Top <= half;
    }

    /// <summary>Whether cells, local to <paramref name="grid"/> or map tiles without one, lie inside the map area.</summary>
    private bool CellsInBounds(EntityUid? grid, Box2i cells)
    {
        var box = new Box2(cells.Left, cells.Bottom, cells.Right, cells.Top);
        if (grid is { } gridUid)
            box = _transform.GetWorldMatrix(gridUid).TransformBox(box);

        return InBounds(box);
    }

    /// <summary>How many grids a session may have: a share per member, up to the session cap.</summary>
    public int GridCap(WGMappingSession session)
    {
        var perPlayer = _cfg.GetCVar(WGMappingModeCVars.GridsPerPlayer);
        return Math.Min(perPlayer * Math.Max(1, session.Members.Count),
            _cfg.GetCVar(WGMappingModeCVars.MaxGridsPerSession));
    }

    public int CountGrids(WGMappingSession session)
    {
        var count = 0;
        foreach (var map in SessionMaps(session.Id))
        {
            var children = Transform(map).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (HasComp<MapGridComponent>(child))
                    count++;
            }
        }

        return count;
    }

    /// <summary>Entities across the session's maps, counted at most once a second.</summary>
    public int EntityCount(WGMappingSession session)
    {
        var now = _timing.CurTime;
        if (now - session.CountedAt < CountLifetime)
            return session.EntityCount;

        var count = 0;
        foreach (var map in SessionMaps(session.Id))
        {
            count += CountTree(map) - 1;
        }

        // A running live test is the session's copy of itself plus the range; it counts against the same cap.
        foreach (var map in TestMaps(session.Id))
        {
            count += CountTree(map) - 1;
        }

        session.EntityCount = count;
        session.CountedAt = now;
        return count;
    }

    /// <summary>An entity and everything under it.</summary>
    private int CountTree(EntityUid root)
    {
        var count = 0;
        var stack = new Stack<EntityUid>();
        stack.Push(root);
        while (stack.TryPop(out var uid))
        {
            count++;
            var children = Transform(uid).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                stack.Push(child);
            }
        }

        return count;
    }

    /// <summary>
    /// Entities whose world position falls in a cell of a grid, whatever they are parented to. Entities in
    /// <paramref name="moving"/>, and anything under them, aren't counted.
    /// </summary>
    private int EntitiesOnTile(EntityUid grid, Vector2i cell, HashSet<EntityUid>? moving = null)
    {
        var count = 0;
        var invMatrix = _transform.GetInvWorldMatrix(grid);
        foreach (var uid in _lookup.GetLocalEntitiesIntersecting(grid, cell, 0f))
        {
            if (uid == grid || moving != null && UnderAny(uid, grid, moving))
                continue;

            var local = Vector2.Transform(_transform.GetWorldPosition(uid), invMatrix);
            if (MappingToolsMath.CellOf(local) == cell)
                count++;
        }

        return count;
    }

    /// <summary>Whether an entity, or a parent of it below <paramref name="stop"/>, is in <paramref name="set"/>.</summary>
    private bool UnderAny(EntityUid uid, EntityUid stop, HashSet<EntityUid> set)
    {
        while (uid.IsValid() && uid != stop)
        {
            if (set.Contains(uid))
                return true;

            uid = Transform(uid).ParentUid;
        }

        return false;
    }

    /// <summary>Decals on a grid whose centre falls in the cell.</summary>
    private int DecalsOnTile(EntityUid grid, Vector2i cell)
    {
        var count = 0;
        var centre = new Vector2(cell.X + 0.5f, cell.Y + 0.5f);
        foreach (var (_, decal) in _decals.GetDecalsInRange(grid, centre, 1.5f))
        {
            if (MappingToolsMath.CellOf(decal.Coordinates + new Vector2(0.5f)) == cell)
                count++;
        }

        return count;
    }

    /// <summary>Whether mappers may not place a prototype: abstract, hidden, or carrying a denied component.</summary>
    private bool IsDenied(EntityPrototype prototype)
    {
        return prototype.Abstract || prototype.HideSpawnMenu || CarriesDenied(prototype, 0);
    }

    /// <summary>Whether a prototype carries a denied component.</summary>
    public bool CarriesDenied(EntityPrototype prototype)
    {
        return CarriesDenied(prototype, 0);
    }

    private bool CarriesDenied(EntityPrototype prototype, int depth)
    {
        foreach (var (name, entry) in prototype.Components)
        {
            if (_deniedComponents.Contains(name) || DeniesComponent(entry.Component, depth))
                return true;
        }

        return false;
    }

    /// <summary>
    /// The components denied only with certain data: a radio that hears every channel, a warp point ghosts follow
    /// (Nar'Sie, the singularity, the nuke disk), and a despawn that leaves something denied behind.
    /// </summary>
    private bool DeniesComponent(IComponent component, int depth)
    {
        switch (component)
        {
            case ActiveRadioComponent radio:
                return radio.GlobalReceive || radio.ReceiveAllChannels;
            case WarpPointComponent warp:
                return warp.Follow;
            case SpawnOnDespawnComponent spawn:
                return depth >= MaxSpawnChain ||
                       !_prototypes.TryIndex<EntityPrototype>(spawn.Prototype, out var spawned) ||
                       CarriesDenied(spawned, depth + 1);
            default:
                return false;
        }
    }

    /// <summary>Whether a live entity carries a denied component.</summary>
    public bool HasDeniedComponent(EntityUid uid)
    {
        foreach (var type in _deniedTypes)
        {
            if (HasComp(uid, type))
                return true;
        }

        return TryComp(uid, out ActiveRadioComponent? radio) && DeniesComponent(radio, 0) ||
               TryComp(uid, out WarpPointComponent? warp) && DeniesComponent(warp, 0) ||
               TryComp(uid, out SpawnOnDespawnComponent? spawn) && DeniesComponent(spawn, 0);
    }

    public WGMappingLimitsState GetLimits(WGMappingSession session)
    {
        return new WGMappingLimitsState(CountGrids(session), GridCap(session), EntityCount(session),
            _cfg.GetCVar(WGMappingModeCVars.MaxEntities), MapSize);
    }

    /// <summary>
    /// The size limits of one mapping tools request: cells selected, entities touched and decals carried.
    /// </summary>
    private bool CheckWorkLimits(WGMappingCanEditEvent ev)
    {
        var maxCells = _cfg.GetCVar(WGMappingModeCVars.MaxSelectionCells);
        if (ev.SelectionCells > maxCells)
        {
            Cancel(ev, "wg-mapping-mode-limit-selection", ("max", maxCells));
            return false;
        }

        var maxEntities = _cfg.GetCVar(WGMappingModeCVars.MaxEditEntities);
        if (ev.TouchedEntities > maxEntities)
        {
            Cancel(ev, "wg-mapping-mode-limit-edit-entities", ("max", maxEntities));
            return false;
        }

        var maxDecals = _cfg.GetCVar(WGMappingModeCVars.MaxEditDecals);
        if (ev.Decals > maxDecals || ev.DecalCells?.Count > maxDecals)
        {
            Cancel(ev, "wg-mapping-mode-limit-edit-decals", ("max", maxDecals));
            return false;
        }

        return true;
    }

    /// <summary>
    /// The area, grid, entity, per-tile entity and per-tile decal limits of a mapping tools edit or paste.
    /// </summary>
    private void CheckEditLimits(WGMappingCanEditEvent ev, WGMappingSession session)
    {
        if (ev.Prototypes != null)
        {
            foreach (var id in ev.Prototypes)
            {
                if (!_prototypes.TryIndex<EntityPrototype>(id, out var prototype) || IsDenied(prototype))
                {
                    Cancel(ev, "wg-mapping-mode-limit-prototype");
                    return;
                }
            }
        }

        if (ev.CarriedPrototypes != null)
        {
            foreach (var id in ev.CarriedPrototypes)
            {
                if (_prototypes.TryIndex<EntityPrototype>(id, out var prototype) && CarriesDenied(prototype))
                {
                    Cancel(ev, "wg-mapping-mode-limit-prototype");
                    return;
                }
            }
        }

        if (ev.Cells is { } cells && !CellsInBounds(ev.Grid, cells))
        {
            Cancel(ev, "wg-mapping-mode-limit-area", ("size", MapSize));
            return;
        }

        if (ev.NewGrid)
        {
            var cap = GridCap(session);
            if (CountGrids(session) >= cap)
            {
                Cancel(ev, "wg-mapping-mode-limit-grids", ("max", cap));
                return;
            }
        }

        var maxEntities = _cfg.GetCVar(WGMappingModeCVars.MaxEntities);
        if (ev.Entities > 0 && EntityCount(session) + ev.Entities > maxEntities)
        {
            Cancel(ev, "wg-mapping-mode-limit-entities", ("max", maxEntities));
            return;
        }

        if (ev.DecalCells is { Count: > 0 } decalCells)
        {
            var maxDecals = _cfg.GetCVar(WGMappingModeCVars.MaxDecalsPerTile);
            foreach (var group in decalCells.GroupBy(c => c))
            {
                var existing = ev.Grid is { } decalGrid ? DecalsOnTile(decalGrid, group.Key) : 0;
                if (existing + group.Count() > maxDecals)
                {
                    Cancel(ev, "wg-mapping-mode-limit-decals-per-tile", ("max", maxDecals));
                    return;
                }
            }
        }

        if (ev.EntityCells is not { Count: > 0 } entityCells)
            return;

        var maxPerTile = _cfg.GetCVar(WGMappingModeCVars.MaxEntitiesPerTile);
        foreach (var group in entityCells.GroupBy(c => c))
        {
            var existing = ev.Grid is { } grid ? EntitiesOnTile(grid, group.Key, ev.Moving) : 0;
            if (existing + group.Count() > maxPerTile)
            {
                Cancel(ev, "wg-mapping-mode-limit-entities-per-tile", ("max", maxPerTile));
                return;
            }
        }
    }

    /// <summary>
    /// Whether a mapper's placement request may be checked at all: mapping is on, they are a present session member,
    /// and they aren't testing their map.
    /// </summary>
    private bool TryGetPlacementSession(ICommonSession player, bool refuseTesting, [NotNullWhen(true)] out WGMappingSession? session)
    {
        if (!Enabled || !TryGetPresent(player, out session))
        {
            session = null;
            return false;
        }

        if (!IsTesting(player))
            return true;

        Log.Debug($"Refused a placement from {player} while they test their map");
        if (refuseTesting)
            Refuse(player, "wg-mapping-test-no-edit");

        session = null;
        return false;
    }

    /// <summary>
    /// The coordinates of a placement on one of the mapper's session maps and inside its area, or a refusal through
    /// <paramref name="fail"/>.
    /// </summary>
    private bool TryGetPlacementTarget(
        ICommonSession player,
        WGMappingSession session,
        NetCoordinates netCoords,
        Action<string, (string, object)[]> fail,
        out EntityUid map,
        out EntityCoordinates coords,
        out MapCoordinates mapCoords)
    {
        map = default;
        mapCoords = default;
        coords = GetCoordinates(netCoords);
        if (!coords.IsValid(EntityManager) || _transform.GetMap(coords) is not { } found || !IsSessionMap(found, session))
        {
            Log.Info($"Dropped a placement from {player} at {netCoords}, off their session's maps");
            fail("wg-mapping-mode-not-your-map", []);
            return false;
        }

        map = found;
        mapCoords = _transform.ToMapCoordinates(coords);
        if (InBounds(mapCoords.Position))
            return true;

        fail("wg-mapping-mode-limit-area", [("size", MapSize)]);
        return false;
    }

    /// <summary>The grid a placement lands on, resolved the way the engine's placement resolves it.</summary>
    private bool TryGetPlacementGrid(EntityCoordinates coords, MapCoordinates mapCoords, out Entity<MapGridComponent> grid)
    {
        if (TryComp(coords.EntityId, out MapGridComponent? own))
        {
            grid = (coords.EntityId, own);
            return true;
        }

        if (_map.TryFindGridAt(mapCoords, out var found, out var foundGrid))
        {
            grid = (found, foundGrid);
            return true;
        }

        grid = default;
        return false;
    }

    /// <summary>A refusal sent once per request, however many of its coordinates fail.</summary>
    private Action<string, (string, object)[]> RefuseOnce(ICommonSession player)
    {
        var refused = false;
        return (key, args) =>
        {
            if (refused)
                return;

            refused = true;
            Refuse(player, key, args);
        };
    }

    /// <summary>
    /// The engine placement gate for a mapper's entities: only on their session's maps, on a grid and within its
    /// limits. Coordinates that fail are taken out of the request; false when none are left. Admins are let through
    /// before this by the sandbox's own check.
    /// </summary>
    public bool AllowPlacement(ICommonSession player, RequestPlaceEntitiesEvent ev)
    {
        if (!TryGetPlacementSession(player, true, out var session) || !TryThrottle(_editThrottle, player, "placement"))
            return false;

        if (!_prototypes.TryIndex<EntityPrototype>(ev.Prototype, out var prototype) || IsDenied(prototype))
        {
            Refuse(player, "wg-mapping-mode-limit-prototype");
            return false;
        }

        var fail = RefuseOnce(player);
        var maxEntities = _cfg.GetCVar(WGMappingModeCVars.MaxEntities);
        var maxPerTile = _cfg.GetCVar(WGMappingModeCVars.MaxEntitiesPerTile);
        var added = new Dictionary<(EntityUid, Vector2i), int>();
        var kept = new List<NetCoordinates>(ev.Coordinates.Count);

        foreach (var netCoords in ev.Coordinates)
        {
            if (!TryGetPlacementTarget(player, session, netCoords, fail, out _, out var coords, out var mapCoords))
                continue;

            if (EntityCount(session) + 1 > maxEntities)
            {
                fail("wg-mapping-mode-limit-entities", [("max", maxEntities)]);
                continue;
            }

            // Mappers build on grids; an entity in space would escape the per-tile count.
            if (!TryGetPlacementGrid(coords, mapCoords, out var grid))
            {
                fail("wg-mapping-mode-limit-off-grid", []);
                continue;
            }

            var cell = _map.TileIndicesFor(grid, grid.Comp, mapCoords);
            added.TryGetValue((grid.Owner, cell), out var already);
            if (EntitiesOnTile(grid, cell) + already >= maxPerTile)
            {
                fail("wg-mapping-mode-limit-entities-per-tile", [("max", maxPerTile)]);
                continue;
            }

            added[(grid.Owner, cell)] = already + 1;
            session.EntityCount++;
            kept.Add(netCoords);
        }

        ev.Coordinates = kept;
        if (kept.Count == 0)
            return false;

        WarnUnsaved(player, prototype.ID);
        return true;
    }

    /// <summary>
    /// The engine placement gate for a mapper's tiles: only on their session's maps and inside their area. Tiles off
    /// every grid go onto the nearest grid, or start a new one if the session has room for it. Coordinates that fail
    /// are taken out of the request; false when none are left.
    /// </summary>
    public bool AllowPlacement(ICommonSession player, RequestPlaceTilesEvent ev)
    {
        if (!TryGetPlacementSession(player, true, out var session) || !TryThrottle(_editThrottle, player, "placement"))
            return false;

        if (!_tileDefs.TryGetDefinition(ev.TileType, out _))
        {
            Refuse(player, "wg-mapping-mode-bad-tile");
            return false;
        }

        var fail = RefuseOnce(player);
        var kept = new List<NetCoordinates>(ev.Coordinates.Count);
        var newGrid = new List<NetCoordinates>();
        var newGridMaps = new HashSet<EntityUid>();

        foreach (var netCoords in ev.Coordinates)
        {
            if (!TryGetPlacementTarget(player, session, netCoords, fail, out var map, out var coords, out var mapCoords))
                continue;

            if (ev.TileType == 0 || TryGetPlacementGrid(coords, mapCoords, out _))
            {
                kept.Add(netCoords);
                continue;
            }

            var routed = RouteOffGridTile(player, map, mapCoords, newGridMaps);
            if (HasComp<MapGridComponent>(routed.EntityId))
                kept.Add(GetNetCoordinates(routed));
            else
                newGrid.Add(GetNetCoordinates(routed));
        }

        // The engine makes one grid per map for a request's tiles off every grid; a drag adds to the grid it began,
        // and the guard removes any grid past the cap that gets through.
        if (newGrid.Count > 0)
        {
            var cap = GridCap(session);
            if (!ev.ContinueDrag && CountGrids(session) + newGridMaps.Count > cap)
                fail("wg-mapping-mode-limit-grids", [("max", cap)]);
            else
                kept.AddRange(newGrid);
        }

        ev.Coordinates = kept;
        return kept.Count > 0;
    }

    /// <summary>The engine placement gate for a mapper's erase: one entity on their session's maps that they may touch.</summary>
    public bool AllowPlacement(ICommonSession player, RequestEraseEntityEvent ev)
    {
        if (!TryGetPlacementSession(player, true, out var session) || !TryThrottle(_editThrottle, player, "erase"))
            return false;

        if (!TryGetEntity(ev.Entity, out var target) || TerminatingOrDeleted(target))
            return false;

        if (Transform(target.Value).MapUid is not { } map || !IsSessionMap(map, session))
        {
            Log.Info($"Dropped an erase of {ToPrettyString(target.Value)} from {player}, off their session's maps");
            Refuse(player, "wg-mapping-mode-not-your-map");
            return false;
        }

        if (HasComp<MapComponent>(target) || !_protection.CanTouch(target.Value))
        {
            Refuse(player, "wg-mapping-mode-erase-refused");
            return false;
        }

        return true;
    }

    /// <summary>
    /// The engine's area erase takes everything in the box but players, ghosts and observers included; mappers erase
    /// areas through Erase mode's tools request instead.
    /// </summary>
    public bool AllowPlacement(ICommonSession player, RequestEraseRectEvent ev)
    {
        if (!TryGetPlacementSession(player, false, out _))
            return false;

        Log.Debug($"Refused an engine area erase from {player}");
        Refuse(player, "wg-mapping-mode-erase-area-tools");
        return false;
    }
}
