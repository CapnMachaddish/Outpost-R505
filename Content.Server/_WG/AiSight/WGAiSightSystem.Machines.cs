using System.Numerics;
using Content.Server.Ame.Components;
using Content.Server.Atmos.Monitor.Components;
using Content.Server.Construction.Components;
using Content.Server.Gravity;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server._Mono.FireControl;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._FarHorizons.Power.Generation.FissionGenerator;
using Content.Shared._Mono.Ships;
using Content.Shared._WG.AiSight;
using Content.Shared.APC;
using Content.Shared.Atmos.Monitor;
using Content.Shared.DeviceLinking.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Electrocution;
using Content.Shared.Emp;
using Content.Shared.Power.Components;
using Content.Shared.Power.Generator;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StationAi;
using Content.Shared.Turrets;
using Content.Shared.UserInterface;
using Content.Shared.Wall;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Server.GameObjects;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.AiSight;

public sealed partial class WGAiSightSystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;

    /// <summary>Ticks in which each machine of a ship is looked at once, so its state moves in steps of a second.</summary>
    private const int MachineTicks = 30;

    /// <summary>How far in front of a wall its machines are drawn, so two on both sides of one don't lie on each other.</summary>
    private const float WallOffset = 0.35f;

    private readonly HashSet<EntityUid> _found = new();
    private readonly List<EntityUid> _lost = new();

    private sealed class Machine
    {
        public WGAiMachineKind Kind;

        /// <summary>The last state the AIs aboard were told.</summary>
        public WGAiMachine Told;
    }

    /// <summary>
    /// Whether a machine has power, a whole AI wire if it has one, and no EMP on it. An APC, a SMES and a substation carry
    /// their own power. What needs none, such as a hand crank, always has it.
    /// </summary>
    private bool Answers(EntityUid uid)
    {
        if (HasComp<EmpDisabledComponent>(uid) || TryComp<StationAiWhitelistComponent>(uid, out var wire) && !wire.Enabled)
            return false;

        if (TryComp<ApcPowerReceiverComponent>(uid, out var receiver))
            return receiver.Powered;

        if (TryComp<ApcComponent>(uid, out var apc) && apc.LastExternalState != ApcExternalPowerState.None)
            return true;

        return !HasComp<PowerNetworkBatteryComponent>(uid) || TryComp<BatteryComponent>(uid, out var battery) && battery.CurrentCharge > 0f;
    }

    public override bool Reports(EntityUid machine)
    {
        return _machinesOn && !TerminatingOrDeleted(machine) && IsFixed(machine, Transform(machine)) && Answers(machine);
    }

    /// <summary>
    /// Whether something is part of what it stands on. Wall buttons, switches and levers are never anchored to a tile, and
    /// count all the same.
    /// </summary>
    private bool IsFixed(EntityUid uid, TransformComponent xform)
    {
        return xform.Anchored
            || xform.ParentUid == xform.GridUid && (HasComp<SignalSwitchComponent>(uid) || HasComp<TwoWayLeverComponent>(uid));
    }

    /// <summary>The machines that report to the AI of a ship, as last looked at. None on a ship without an AI looking round.</summary>
    public List<(EntityUid Machine, WGAiMachineKind Kind)> Reporting(EntityUid ship)
    {
        var reporting = new List<(EntityUid, WGAiMachineKind)>();
        if (!_machinesOn || !_ships.TryGetValue(ship, out var sight))
            return reporting;

        foreach (var (uid, machine) in sight.Machines)
        {
            if ((machine.Told.State & WGAiMachineState.Answers) != 0 && !TerminatingOrDeleted(uid))
                reporting.Add((uid, machine.Kind));
        }

        return reporting;
    }

    /// <summary>Searches the world once for the machines of every ship with an AI awake.</summary>
    private void FindMachines()
    {
        _found.Clear();
        Find<StationAiWhitelistComponent>();

        // These see and report, but no AI can click them.
        Find<FireControllableComponent>();
        Find<ThrusterComponent>();
        Find<DeployableTurretComponent>();
        Find<ShipShieldEmitterComponent>();
        Find<FTLDriveComponent>();
        Find<FuelGeneratorComponent>();
        Find<NuclearReactorComponent>();
        Find<TurbineComponent>();

        foreach (var ship in _ships.Values)
        {
            ship.Found = true;
            _lost.Clear();
            foreach (var uid in ship.MachineOrder)
            {
                if (!_found.Contains(uid))
                    _lost.Add(uid);
            }

            foreach (var uid in _lost)
            {
                Lose(ship, uid);
            }
        }
    }

    private void Find<T>() where T : IComponent
    {
        var query = EntityQueryEnumerator<T, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (!IsFixed(uid, xform)
                || xform.GridUid is not { } grid
                || !_ships.TryGetValue(grid, out var ship)
                || HasComp<StationAiCoreComponent>(uid)
                || !_found.Add(uid)
                || ship.Machines.ContainsKey(uid)
                || !TryComp<MapGridComponent>(grid, out var map))
                continue;

            var machine = new Machine { Kind = KindOf(uid) };
            ship.Machines[uid] = machine;
            ship.MachineOrder.Add(uid);
            Refresh(ship, map, uid, machine);
        }
    }

    private void Lose(ShipSight ship, EntityUid uid)
    {
        if (!ship.Machines.Remove(uid, out var machine))
            return;

        ship.MachineOrder.Remove(uid);
        ship.ChangedMachines.Remove(uid);
        ship.GoneMachines.Add(machine.Told.Machine);
        ship.Map.RemoveEye(uid);
    }

    /// <summary>Looks at a thirtieth of a ship's machines.</summary>
    private void CheckMachines(ShipSight ship, MapGridComponent grid)
    {
        var count = (ship.MachineOrder.Count + MachineTicks - 1) / MachineTicks;
        for (var i = 0; i < count && ship.MachineOrder.Count > 0; i++)
        {
            ship.NextMachine = (ship.NextMachine + 1) % ship.MachineOrder.Count;
            var uid = ship.MachineOrder[ship.NextMachine];
            if (TerminatingOrDeleted(uid) || !IsFixed(uid, Transform(uid)) || Transform(uid).GridUid != ship.Ship)
                Lose(ship, uid);
            else
                Refresh(ship, grid, uid, ship.Machines[uid]);
        }
    }

    private void Refresh(ShipSight ship, MapGridComponent grid, EntityUid uid, Machine machine)
    {
        var answers = Answers(uid);
        var xform = Transform(uid);
        var front = xform.LocalRotation.GetCardinalDir().ToIntVec();
        if (_machinesOn)
        {
            var told = Read(uid, machine.Kind, answers, xform, front);
            if (told != machine.Told)
            {
                machine.Told = told;
                ship.ChangedMachines.Add(uid);
            }
        }

        // A camera, a holopad or a helm with a pilot in it sees by its own component.
        if (!_eyesOn || HasComp<StationAiVisionComponent>(uid))
            return;

        if (answers && Watches(uid, machine.Kind) && EyeOf(machine.Kind) is { Range: > 0f } eye)
        {
            ship.Map.SetEye(uid,
                _map.LocalToTile(ship.Ship, grid, xform.Coordinates),
                eye.Range,
                eye.Front ? front : Vector2i.Zero,
                full: false);
        }
        else
        {
            ship.Map.RemoveEye(uid);
        }
    }

    private WGAiMachineKind KindOf(EntityUid uid)
    {
        if (HasComp<DoorComponent>(uid))
            return WGAiMachineKind.Door;
        if (HasComp<ApcComponent>(uid))
            return WGAiMachineKind.Breaker;
        if (HasComp<AirAlarmComponent>(uid))
            return WGAiMachineKind.AirAlarm;
        if (HasComp<DeployableTurretComponent>(uid))
            return WGAiMachineKind.Turret;
        if (HasComp<FireControllableComponent>(uid))
            return WGAiMachineKind.Gun;
        if (HasComp<ShipShieldEmitterComponent>(uid))
            return WGAiMachineKind.Shield;
        if (HasComp<GravityGeneratorComponent>(uid))
            return WGAiMachineKind.Gravity;
        if (HasComp<FTLDriveComponent>(uid))
            return WGAiMachineKind.Drive;
        if (HasComp<ThrusterComponent>(uid))
            return WGAiMachineKind.Engine;
        if (HasComp<FuelGeneratorComponent>(uid) || HasComp<AmeControllerComponent>(uid)
            || HasComp<NuclearReactorComponent>(uid) || HasComp<TurbineComponent>(uid))
            return WGAiMachineKind.Generator;
        if (HasComp<PowerNetworkBatteryComponent>(uid))
            return WGAiMachineKind.Battery;
        return HasComp<ComputerComponent>(uid) ? WGAiMachineKind.Console : WGAiMachineKind.Other;
    }

    /// <summary>How far each kind of machine sees people, in tiles, and whether only in front of it. Walls stop it.</summary>
    private static (float Range, bool Front) EyeOf(WGAiMachineKind kind)
    {
        return kind switch
        {
            WGAiMachineKind.Door => (1f, false),
            WGAiMachineKind.Breaker or WGAiMachineKind.AirAlarm or WGAiMachineKind.Console => (3f, true),
            WGAiMachineKind.Battery or WGAiMachineKind.Engine => (2f, false),
            WGAiMachineKind.Generator => (3f, false),
            WGAiMachineKind.Shield or WGAiMachineKind.Gravity or WGAiMachineKind.Drive => (4f, false),
            WGAiMachineKind.Gun => (5f, false),
            WGAiMachineKind.Turret => (6f, false),
            _ => (0f, false),
        };
    }

    /// <summary>Whether a machine that answers also runs: a breaker switched off and a generator standing still see nothing.</summary>
    private bool Watches(EntityUid uid, WGAiMachineKind kind)
    {
        return kind switch
        {
            WGAiMachineKind.Breaker => !TryComp<ApcComponent>(uid, out var apc) || apc.MainBreakerEnabled,
            WGAiMachineKind.Generator => !TryComp<FuelGeneratorComponent>(uid, out var generator) || generator.On,
            _ => true,
        };
    }

    private WGAiMachine Read(EntityUid uid, WGAiMachineKind kind, bool answers, TransformComponent xform, Vector2i front)
    {
        var at = xform.LocalPosition;
        if (HasComp<WallMountComponent>(uid))
            at += new Vector2(front.X, front.Y) * WallOffset;

        var state = WGAiMachineState.None;
        byte value = 0;
        if (answers)
        {
            state = WGAiMachineState.Answers;
            if (TryComp<StationAiWhitelistComponent>(uid, out var machine) && !machine.WGNeedsCamera)
                state |= WGAiMachineState.Works;

            state |= StateOf(uid, kind, out value);
        }

        return new WGAiMachine(GetNetEntity(uid), WGAiSightUnits.Pack(at.X), WGAiSightUnits.Pack(at.Y), kind, state, value);
    }

    private WGAiMachineState StateOf(EntityUid uid, WGAiMachineKind kind, out byte value)
    {
        value = 0;
        var state = WGAiMachineState.None;
        switch (kind)
        {
            case WGAiMachineKind.Door:
                if (CompOrNull<DoorComponent>(uid)?.State is DoorState.Open or DoorState.Opening)
                    state |= WGAiMachineState.Active;
                if (CompOrNull<DoorBoltComponent>(uid)?.BoltsDown == true)
                    state |= WGAiMachineState.Bolted;
                if (CompOrNull<ElectrifiedComponent>(uid)?.Enabled == true)
                    state |= WGAiMachineState.Shocked;
                break;

            case WGAiMachineKind.Breaker:
            case WGAiMachineKind.Battery:
                if (CompOrNull<ApcComponent>(uid)?.MainBreakerEnabled != false)
                    state |= WGAiMachineState.Active;
                if (TryComp<BatteryComponent>(uid, out var battery) && battery.MaxCharge > 0f)
                {
                    state |= WGAiMachineState.Counted;
                    value = (byte) Math.Clamp(MathF.Round(battery.CurrentCharge / battery.MaxCharge * 100f), 0f, 100f);
                }
                break;

            case WGAiMachineKind.AirAlarm:
                state |= CompOrNull<AirAlarmComponent>(uid)?.State switch
                {
                    AtmosAlarmType.Warning => WGAiMachineState.Warning,
                    AtmosAlarmType.Danger => WGAiMachineState.Danger,
                    _ => WGAiMachineState.None,
                };
                break;

            case WGAiMachineKind.Gun:
                var ammo = new GetAmmoCountEvent();
                RaiseLocalEvent(uid, ref ammo);
                if (ammo.Capacity > 0)
                {
                    state |= WGAiMachineState.Counted;
                    value = (byte) Math.Clamp(ammo.Count, 0, byte.MaxValue);
                }
                break;

            case WGAiMachineKind.Console:
                if (CompOrNull<ActivatableUIComponent>(uid)?.Key is { } key && _ui.IsUiOpen(uid, key))
                    state |= WGAiMachineState.Active;
                break;

            case WGAiMachineKind.Generator:
                if (Watches(uid, kind))
                    state |= WGAiMachineState.Active;
                break;
        }

        return state;
    }
}
