using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Server.Atmos.Piping.Unary.EntitySystems;
using Content.Server.DeviceNetwork.Systems;
using Content.Server.NodeContainer.Nodes;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.RaceVox;
using Content.Shared.Atmos;
using Content.Shared.Construction;
using Content.Shared.Construction.Components;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.NodeContainer;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Tag;
using Content.Shared.Tools.Systems;
using Content.Shared.Wall;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceVox.NestKit;

/// <summary>
/// A flatpack that turns a small sealed room into one a Vox can breathe in. Its machines only run while the alarm that
/// comes with them hangs on a wall of that room, with power, and tells everyone else what the air is.
/// </summary>
public sealed partial class WGNestKitSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private DeviceListSystem _devices = default!;
    [Dependency] private GasVentPumpSystem _vents = default!;
    [Dependency] private GasVentScrubberSystem _scrubbers = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tag = default!;

    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private static readonly AtmosDirection[] Ways = { AtmosDirection.North, AtmosDirection.South, AtmosDirection.East, AtmosDirection.West };

    /// <summary>How often the machines are held against their alarm and their room, as walls and doors change.</summary>
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(3);

    private TimeSpan _nextCheck;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGNestKitPackComponent, InteractUsingEvent>(OnUnpack, before: new[] { typeof(SharedFlatpackSystem) });
        SubscribeLocalEvent<WGNestKitComponent, MapInitEvent>(OnKitMapInit);
        SubscribeLocalEvent<WGNestMachineComponent, ComponentStartup>(OnMachineStartup);
        SubscribeLocalEvent<WGNestMachineComponent, AnchorStateChangedEvent>(OnMachineAnchored);
        SubscribeLocalEvent<WGNestAlarmPackComponent, AfterInteractEvent>(OnAlarmUsed);
        SubscribeLocalEvent<WGNestAlarmPackComponent, WGHangNestAlarmDoAfterEvent>(OnAlarmHung);
        SubscribeLocalEvent<WGNestAlarmComponent, EntityTerminatingEvent>(OnAlarmGone);
        SubscribeLocalEvent<WGNestAlarmComponent, PowerChangedEvent>(OnAlarmPower);
        SubscribeLocalEvent<WGNestAlarmComponent, ExaminedEvent>(OnAlarmExamined);
    }

    #region Unpacking

    // Flatpacks and WGFlatpackFootprint look for floor and room; this looks at the air and the pipes.
    private void OnUnpack(Entity<WGNestKitPackComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<FlatpackComponent>(ent, out var flatpack) || !_tool.HasQuality(args.Used, flatpack.QualityNeeded)
            || _container.IsEntityInContainer(ent))
            return;

        var xform = Transform(ent);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        if (Refusal(ent.Comp, (gridUid, grid), _map.TileIndicesFor(gridUid, grid, xform.Coordinates)) is not { } refusal)
            return;

        _popup.PopupEntity(Loc.GetString(refusal), ent, args.User);
        args.Handled = true;
    }

    /// <summary>Why a nest can't be set out here, or null if it can.</summary>
    private string? Refusal(WGNestKitPackComponent pack, Entity<MapGridComponent> grid, Vector2i center)
    {
        if (FindRoom(grid, center, pack.MaxRoom) is not { } room)
            return "wg-nest-kit-not-sealed";

        foreach (var offset in pack.Tiles)
        {
            if (!room.Contains(center + offset))
                return "flatpack-unpack-no-room";

            if (HasPipe(grid, center + offset))
                return "wg-nest-kit-pipes";
        }

        return null;
    }

    /// <summary>The tiles air can reach from here, or null if it gets out to space or to more tiles than allowed.</summary>
    private HashSet<Vector2i>? FindRoom(Entity<MapGridComponent> grid, Vector2i start, int most)
    {
        if (!HasFloor(grid, start))
            return null;

        var room = new HashSet<Vector2i> { start };
        var open = new Queue<Vector2i>();
        open.Enqueue(start);
        while (open.TryDequeue(out var tile))
        {
            foreach (var way in Ways)
            {
                var next = tile.Offset(way);
                if (room.Contains(next) || _atmosphere.IsTileAirBlocked(grid, tile, way, grid.Comp)
                    || _atmosphere.IsTileAirBlocked(grid, next, way.GetOpposite(), grid.Comp))
                    continue;

                if (!HasFloor(grid, next) || room.Count >= most)
                    return null;

                room.Add(next);
                open.Enqueue(next);
            }
        }

        return room;
    }

    private bool HasFloor(Entity<MapGridComponent> grid, Vector2i tile)
    {
        return _map.TryGetTileRef(grid.Owner, grid.Comp, tile, out var floor) && !floor.Tile.IsEmpty;
    }

    private bool HasPipe(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntities(grid.Owner, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (TryComp<NodeContainerComponent>(uid.Value, out var nodes) && nodes.Nodes.Values.Any(node => node is PipeNode))
                return true;
        }

        return false;
    }

    private void OnKitMapInit(Entity<WGNestKitComponent> ent, ref MapInitEvent args)
    {
        QueueDel(ent);
        var xform = Transform(ent);
        if (xform.GridUid == null)
            return;

        var coords = xform.Coordinates;
        foreach (var piece in ent.Comp.Pieces)
        {
            // Pipes face the way they are spawned.
            var uid = SpawnAttachedTo(piece.Id, coords.Offset(piece.Offset), rotation: piece.Facing.ToAngle());
            if (piece.Anchor)
                _transform.AnchorEntity(uid);
        }
    }

    #endregion

    #region Machines

    // A vent doesn't save whether it was on.
    private void OnMachineStartup(Entity<WGNestMachineComponent> ent, ref ComponentStartup args)
    {
        if (TryComp<GasVentPumpComponent>(ent, out var vent))
            vent.Enabled = ent.Comp is { Watched: true, Wanted: true };
    }

    // Taken off its tile, it loses its alarm for good: put down elsewhere, it would change air nobody watches.
    private void OnMachineAnchored(Entity<WGNestMachineComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (args.Anchored || TerminatingOrDeleted(ent))
            return;

        if (TryComp<DeviceNetworkComponent>(ent, out var device))
        {
            foreach (var alarm in device.DeviceLists.ToArray())
            {
                if (HasComp<WGNestAlarmComponent>(alarm) && !TerminatingOrDeleted(alarm))
                    _devices.UpdateDeviceList(alarm, _devices.GetAllDevices(alarm).Where(other => other != ent.Owner).ToList());
            }
        }

        Check(ent);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + CheckInterval;
        var query = EntityQueryEnumerator<WGNestMachineComponent>();
        while (query.MoveNext(out var uid, out var machine))
        {
            Check((uid, machine));
        }
    }

    /// <summary>
    /// Stops a machine no alarm watches over, whoever switched it on, and lets it go on as it was once one does.
    /// </summary>
    private void Check(Entity<WGNestMachineComponent> ent)
    {
        var watched = IsWatched(ent);
        if (watched == ent.Comp.Watched)
        {
            if (!watched && IsEnabled(ent))
                SetEnabled(ent, false);
            return;
        }

        if (!watched)
            ent.Comp.Wanted = IsEnabled(ent);

        ent.Comp.Watched = watched;
        SetEnabled(ent, watched && ent.Comp.Wanted);
    }

    /// <summary>Whether a nest alarm the machine is linked to has power and hangs on a wall of the sealed room the machine is in.</summary>
    private bool IsWatched(Entity<WGNestMachineComponent> ent)
    {
        var xform = Transform(ent);
        if (!xform.Anchored || xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid)
            || !TryComp<DeviceNetworkComponent>(ent, out var device))
            return false;

        HashSet<Vector2i>? room = null;
        foreach (var alarm in device.DeviceLists)
        {
            if (TerminatingOrDeleted(alarm) || !HasComp<WGNestAlarmComponent>(alarm) || !_power.IsPowered(alarm))
                continue;

            var alarmXform = Transform(alarm);
            if (!alarmXform.Anchored || alarmXform.GridUid != gridUid)
                continue;

            room ??= FindRoom((gridUid, grid), _map.TileIndicesFor(gridUid, grid, xform.Coordinates), ent.Comp.MaxRoom);
            if (room == null)
                return false;

            var wall = _map.TileIndicesFor(gridUid, grid, alarmXform.Coordinates);
            if (Ways.Any(way => room.Contains(wall.Offset(way))))
                return true;
        }

        return false;
    }

    private bool IsEnabled(EntityUid uid)
    {
        return TryComp<GasVentPumpComponent>(uid, out var vent) && vent.Enabled
               || TryComp<GasVentScrubberComponent>(uid, out var scrubber) && scrubber.Enabled;
    }

    private void SetEnabled(EntityUid uid, bool enabled)
    {
        if (TryComp<GasVentPumpComponent>(uid, out var vent))
            _vents.WgSetEnabled((uid, vent), enabled);

        if (TryComp<GasVentScrubberComponent>(uid, out var scrubber))
            _scrubbers.WgSetEnabled((uid, scrubber), enabled);
    }

    #endregion

    #region The alarm

    private void OnAlarmUsed(Entity<WGNestAlarmPackComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } wall || !_tag.HasTag(wall, WallTag))
            return;

        args.Handled = true;
        TryHang(ent, args.User, wall);
    }

    /// <summary>Begins to hang the alarm on a wall, or says why not.</summary>
    public bool TryHang(Entity<WGNestAlarmPackComponent> ent, EntityUid user, EntityUid wall)
    {
        return CanHang(ent, user, wall, out _, out _) && _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.HangTime,
            new WGHangNestAlarmDoAfterEvent(), ent, wall, ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private bool CanHang(Entity<WGNestAlarmPackComponent> ent, EntityUid user, EntityUid wall, out Direction facing, out List<Entity<WGNestMachineComponent>> machines)
    {
        facing = Direction.Invalid;
        machines = new List<Entity<WGNestMachineComponent>>();
        var xform = Transform(wall);
        if (!xform.Anchored || xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        var tile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var way = _map.TileIndicesFor(gridUid, grid, _transform.GetMapCoordinates(user)) - tile;
        string? refusal = null;
        if (Math.Abs(way.X) + Math.Abs(way.Y) != 1)
            refusal = "wg-nest-alarm-crooked";
        else if (IsFaceTaken((gridUid, grid), tile, facing = way.AsDirection()))
            refusal = "wg-nest-alarm-taken";
        else if ((machines = FindMachines((gridUid, grid), tile, way)).Count == 0)
            refusal = "wg-nest-alarm-no-machines";

        if (refusal == null)
            return true;

        _popup.PopupEntity(Loc.GetString(refusal), wall, user);
        return false;
    }

    private bool IsFaceTaken(Entity<MapGridComponent> grid, Vector2i tile, Direction facing)
    {
        var anchored = _map.GetAnchoredEntities(grid.Owner, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<WallMountComponent>(uid.Value) && Transform(uid.Value).LocalRotation.GetCardinalDir() == facing)
                return true;
        }

        return false;
    }

    /// <summary>
    /// The nest machines of one sealed room the wall borders: the room of the one who hangs the alarm if it has any, else
    /// the one behind the wall or beside it.
    /// </summary>
    private List<Entity<WGNestMachineComponent>> FindMachines(Entity<MapGridComponent> grid, Vector2i wall, Vector2i way)
    {
        var found = new List<Entity<WGNestMachineComponent>>();
        var aside = new Vector2i(way.Y, way.X);
        foreach (var side in new[] { way, -way, aside, -aside })
        {
            var query = EntityQueryEnumerator<WGNestMachineComponent, TransformComponent>();
            HashSet<Vector2i>? room = null;
            while (query.MoveNext(out var uid, out var machine, out var xform))
            {
                if (!xform.Anchored || xform.GridUid != grid.Owner)
                    continue;

                room ??= FindRoom(grid, wall + side, machine.MaxRoom);
                if (room == null)
                    break;

                if (room.Contains(_map.TileIndicesFor(grid.Owner, grid.Comp, xform.Coordinates)))
                    found.Add((uid, machine));
            }

            if (found.Count > 0)
                break;
        }

        return found;
    }

    private void OnAlarmHung(Entity<WGNestAlarmPackComponent> ent, ref WGHangNestAlarmDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } wall || TerminatingOrDeleted(wall)
            || !CanHang(ent, args.User, wall, out var facing, out var machines))
            return;

        args.Handled = true;
        var alarm = SpawnAttachedTo(ent.Comp.Alarm, Transform(wall).Coordinates, rotation: facing.ToAngle());
        _devices.UpdateDeviceList(alarm, machines.Select(machine => machine.Owner));
        foreach (var machine in machines)
        {
            machine.Comp.Wanted = true;
            Check(machine);
        }

        QueueDel(ent);
    }

    // Before its device list is emptied.
    private void OnAlarmGone(Entity<WGNestAlarmComponent> ent, ref EntityTerminatingEvent args)
    {
        CheckLinked(ent);
    }

    private void OnAlarmPower(Entity<WGNestAlarmComponent> ent, ref PowerChangedEvent args)
    {
        CheckLinked(ent);
    }

    private void CheckLinked(EntityUid alarm)
    {
        if (!TryComp<DeviceListComponent>(alarm, out var list))
            return;

        foreach (var device in _devices.GetAllDevices(alarm, list))
        {
            if (!TerminatingOrDeleted(device) && TryComp<WGNestMachineComponent>(device, out var machine))
                Check((device, machine));
        }
    }

    private void OnAlarmExamined(Entity<WGNestAlarmComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ReadAir(ent)));
    }

    /// <summary>What the alarm says of the air at its machines, for those who breathe oxygen and for Vox.</summary>
    public string ReadAir(Entity<WGNestAlarmComponent> ent)
    {
        if (!TryComp<DeviceListComponent>(ent, out var list))
            return "wg-nest-alarm-nothing";

        foreach (var device in _devices.GetAllDevices(ent, list))
        {
            if (!HasComp<WGNestMachineComponent>(device) || _atmosphere.GetContainingMixture(device) is not { } air || air.TotalMoles <= 0f)
                continue;

            var share = air.GetMoles(Gas.Oxygen) / air.TotalMoles;
            if (share * air.Pressure < ent.Comp.LeastOxygen)
                return share > ent.Comp.MostOxygen ? "wg-nest-alarm-nobody" : "wg-nest-alarm-vox-air";

            return "wg-nest-alarm-oxygen";
        }

        return "wg-nest-alarm-nothing";
    }

    #endregion
}
