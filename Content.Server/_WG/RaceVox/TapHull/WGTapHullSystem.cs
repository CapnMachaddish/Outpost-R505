using System.Numerics;
using Content.Server.Actions;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.RaceVox;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared.Atmos;
using Content.Shared.DoAfter;
using Content.Shared.Popups;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.RaceVox.TapHull;

/// <summary>
/// A knock on a wall or a shut door, heard on both sides of it, and then what the echo tells: solid or not, air or
/// none, and heat. It never tells of people or things, and names no gas.
/// </summary>
public sealed partial class WGTapHullSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGVoxBodySystem _body = default!;

    /// <summary>Pressure in kPa under which there is no echo.</summary>
    private const float NoAir = 1f;

    /// <summary>Below this many kelvin a hull feels cold, above the other it burns.</summary>
    private const float Cold = Atmospherics.T0C;
    private const float Hot = Atmospherics.T0C + 50f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHullTapperComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGHullTapperComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGHullTapperComponent, WGTapHullActionEvent>(OnAction);
        SubscribeLocalEvent<WGHullTapperComponent, WGTapHullDoAfterEvent>(OnListened);
    }

    private void OnMapInit(Entity<WGHullTapperComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGHullTapperComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
    }

    // Handled only once it has knocked, so a refusal costs no wait and stopping early saves none.
    private void OnAction(Entity<WGHullTapperComponent> ent, ref WGTapHullActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TryTap(ent, args.Target);
    }

    /// <summary>Knocks and begins to listen, or says why not.</summary>
    public bool TryTap(Entity<WGHullTapperComponent> ent, EntityUid target)
    {
        if (!_body.CanAct(ent, freeHand: true) || !TryGetFarSide(ent, target, out var wall))
            return false;

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.Listen, new WGTapHullDoAfterEvent(), ent, target)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            }))
            return false;

        Knock(ent, wall);
        return true;
    }

    private void OnListened(Entity<WGHullTapperComponent> ent, ref WGTapHullDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target)
            return;

        args.Handled = true;
        if (_body.CanAct(ent) && TryGetFarSide(ent, target, out var wall))
            _popup.PopupEntity(Read(wall), target, ent, PopupType.Medium);
    }

    /// <summary>What the echo from the far side of a wall says.</summary>
    public string Read(WGTappedWall wall)
    {
        // Another hull may lie against this one, as at a dock.
        var (grid, tile) = (wall.Grid, wall.Far);
        if (!HasFloor(grid, tile)
            && _map.TryFindGridAt(_transform.ToMapCoordinates(_map.GridTileToLocal(grid, grid.Comp, tile)), out var otherUid, out var other)
            && otherUid != grid.Owner)
        {
            tile = _map.TileIndicesFor(otherUid, other, _transform.ToMapCoordinates(_map.GridTileToLocal(grid, grid.Comp, tile)));
            grid = (otherUid, other);
        }

        if (_atmosphere.IsTileAirBlocked(grid, tile, mapGridComp: grid.Comp))
            return Loc.GetString("wg-tap-hull-solid");

        var air = _atmosphere.GetTileMixture(grid.Owner, Transform(grid).MapUid, tile);
        if (air == null || air.Pressure < NoAir)
            return Loc.GetString(HasFloor(grid, tile) ? "wg-tap-hull-no-air" : "wg-tap-hull-space");

        var line = Loc.GetString(air.Pressure switch
        {
            < Atmospherics.WarningLowPressure => "wg-tap-hull-thin",
            > Atmospherics.WarningHighPressure => "wg-tap-hull-heavy",
            _ => "wg-tap-hull-air",
        });

        return air.Temperature switch
        {
            < Cold => Loc.GetString("wg-tap-hull-cold", ("line", line)),
            > Hot => Loc.GetString("wg-tap-hull-hot", ("line", line)),
            _ => line,
        };
    }

    /// <summary>Finds the tile right behind a wall or a shut door from where the body stands, or says why it can't.</summary>
    private bool TryGetFarSide(EntityUid user, EntityUid target, out WGTappedWall wall)
    {
        wall = default;
        var xform = Transform(target);
        if (!xform.Anchored || xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
        {
            _body.Tell(user, "wg-tap-hull-not-a-wall");
            return false;
        }

        var tile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        if (!IsWall((gridUid, grid), tile, out var open))
        {
            _body.Tell(user, open ? "wg-tap-hull-open" : "wg-tap-hull-not-a-wall");
            return false;
        }

        var way = tile - _map.TileIndicesFor(gridUid, grid, _transform.GetMapCoordinates(user));
        if (Math.Abs(way.X) + Math.Abs(way.Y) != 1)
        {
            _body.Tell(user, "wg-tap-hull-crooked");
            return false;
        }

        wall = new WGTappedWall((gridUid, grid), tile - way, tile, tile + way);
        return true;
    }

    /// <summary>
    /// Whether something on the tile closes all of it, so that a sign or a lamp on a wall counts as the wall. A thin pane
    /// closes one side only and doesn't count.
    /// </summary>
    private bool IsWall(Entity<MapGridComponent> grid, Vector2i tile, out bool open)
    {
        open = false;
        var anchored = _map.GetAnchoredEntities(grid.Owner, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (!TryComp<AirtightComponent>(uid.Value, out var airtight))
                continue;

            if (airtight.AirBlocked && airtight.AirBlockedDirection == AtmosDirection.All)
                return true;

            open |= !airtight.AirBlocked;
        }

        return false;
    }

    private bool HasFloor(Entity<MapGridComponent> grid, Vector2i tile)
    {
        return _map.TryGetTileRef(grid.Owner, grid.Comp, tile, out var floor) && !floor.Tile.IsEmpty;
    }

    /// <summary>Plays the knock on each side of the wall for the people on that side, so the wall doesn't swallow it for either.</summary>
    private void Knock(Entity<WGHullTapperComponent> ent, WGTappedWall wall)
    {
        var center = Position(wall, wall.Wall);
        var way = Position(wall, wall.Far).Position - center.Position;
        var near = Filter.Empty();
        var far = Filter.Empty();
        foreach (var session in Filter.Empty().AddInRange(center, ent.Comp.KnockRange).Recipients)
        {
            if (session.AttachedEntity is not { } listener)
                continue;

            var offset = _transform.GetWorldPosition(listener) - center.Position;
            (Vector2.Dot(offset, way) > 0f ? far : near).AddPlayer(session);
        }

        Knock(ent.Comp, near, wall, wall.Near);
        Knock(ent.Comp, far, wall, wall.Far);
    }

    private void Knock(WGHullTapperComponent comp, Filter listeners, WGTappedWall wall, Vector2i tile)
    {
        var coords = _map.GridTileToLocal(wall.Grid, wall.Grid.Comp, tile);
        _audio.PlayStatic(comp.Knock, listeners, coords, true, AudioParams.Default.WithMaxDistance(comp.KnockRange + 3f).WithVolume(4f));
        listeners.RemoveWhereAttachedEntity(HasComp<DeafComponent>);
        _popup.PopupCoordinates(Loc.GetString("wg-tap-hull-knock"), coords, listeners, true, PopupType.Medium);
    }

    private MapCoordinates Position(WGTappedWall wall, Vector2i tile)
    {
        return _transform.ToMapCoordinates(_map.GridTileToLocal(wall.Grid, wall.Grid.Comp, tile));
    }
}

/// <summary>A wall someone knocks on: the tile in front of it, its own, and the one behind it, all on its grid.</summary>
public readonly record struct WGTappedWall(Entity<MapGridComponent> Grid, Vector2i Near, Vector2i Wall, Vector2i Far);
