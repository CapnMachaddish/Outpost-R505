using System.Numerics;
using Content.Server._CE.ZLevels.Core;
using Content.Server._Mono.NPC.HTN;
using Content.Server.Physics.Controllers;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Mono.Detection;
using Content.Shared._Mono.Shuttles;
using Content.Shared._NF.Shuttles.Events;
using Content.Shared._WG.RadarMenu;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.RadarMenu;

/// <summary>
/// "Keep station" from the radar menu: the helm holds its ship a set distance off another ship or station and follows
/// when it moves, until the pilot cancels, takes the controls or loses the contact.
/// </summary>
public sealed partial class WGAutoDockSystem
{
    [Dependency] private CEZLevelsSystem _zLevels = default!;
    [Dependency] private DetectionSystem _detection = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;

    /// <summary>The nearest and farthest a ship keeps station, hull to hull, in metres.</summary>
    public const float MinStation = 20f;
    public const float MaxStation = 2000f;

    /// <summary>How far the ship may drift in or out before it corrects: a share of the distance, and never less than this many metres.</summary>
    private const float StationSlack = 0.15f;
    private const float MinStationSlack = 8f;

    /// <summary>The speed against the target, in m/s, below which a ship in place coasts instead of thrusting.</summary>
    private const float StationDrift = 1f;

    private static readonly TimeSpan StationCheckGap = TimeSpan.FromSeconds(0.5);

    /// <summary>How long a ship keeps station with nobody aboard, and how often that is looked at.</summary>
    public static readonly TimeSpan UnmannedTime = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan MannedCheckGap = TimeSpan.FromSeconds(10);

    private readonly HashSet<EntityUid> _stationDocked = new();

    private void InitializeStation()
    {
        Subs.BuiEvents<ShuttleConsoleComponent>(ShuttleConsoleUiKey.Key, subs =>
        {
            subs.Event<WGKeepStationRequestMessage>(OnStationRequest);
        });
        SubscribeLocalEvent<WGKeepStationComponent, ShuttleConsoleAutopilotPositionMessage>(OnStationOtherAutopilot);
    }

    private void OnStationRequest(Entity<ShuttleConsoleComponent> ent, ref WGKeepStationRequestMessage args)
    {
        if (TryGetEntity(args.Grid, out var grid))
            TryKeepStation(ent, grid.Value, args.Distance, args.Actor);
    }

    /// <summary>Starts keeping station on a grid. False, with the pilot told why, when the helm can't.</summary>
    public bool TryKeepStation(Entity<ShuttleConsoleComponent> console, EntityUid target, float distance, EntityUid? pilot)
    {
        if (RefusesPilot(console, pilot))
            return false;

        if (!float.IsFinite(distance) || !TryGetShip(console, target, out var ship) || !OnRadar(console, target))
        {
            Tell(console, pilot, "wg-radar-menu-dock-out-of-reach");
            return false;
        }

        _stationDocked.Clear();
        _shuttle.GetAllDockedShuttlesIgnoringFTLLock(ship, _stationDocked);
        if (_stationDocked.Contains(target))
        {
            Tell(console, pilot, "wg-radar-menu-station-docked");
            return false;
        }

        // A docking stops at once. A flying autopilot takes its steering with it as it shuts down, so that is waited for.
        if (HasComp<WGAutoDockComponent>(console))
        {
            _steering.Stop(console.Owner);
            RemComp<WGAutoDockComponent>(console);
        }

        var flying = AutopilotEngaged(console);
        StopAutopilot(console);
        RemCompDeferred<WGAutoOrbitComponent>(console);

        var station = EnsureComp<WGKeepStationComponent>(console);
        station.Target = target;
        station.Distance = Math.Clamp(distance, MinStation, MaxStation);
        station.Pilot = pilot;
        station.NextCheck = _timing.CurTime;
        station.LastManned = station.NextMannedCheck = _timing.CurTime;
        station.ReleaseUntil = flying ? _timing.CurTime + ReleaseWait : null;
        if (!flying)
            SteerStation(console, station, ship);

        Tell(console, pilot, "wg-radar-menu-station-started", ("grid", ContactName(console, target)), ("distance", (int) station.Distance));
        return true;
    }

    private void UpdateStation()
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGKeepStationComponent>();
        while (query.MoveNext(out var uid, out var station))
        {
            if (now < station.NextCheck)
                continue;

            station.NextCheck = now + StationCheckGap;
            if (AdvanceStation(uid, station) is not { } reason)
                continue;

            _steering.Stop(uid);
            RemCompDeferred<WGKeepStationComponent>(uid);
            Tell(uid, station.Pilot, reason);
        }
    }

    /// <summary>One check of a ship keeping station: null while it carries on, else the message for the pilot.</summary>
    public string? AdvanceStation(EntityUid console, WGKeepStationComponent station)
    {
        if (TerminatingOrDeleted(station.Target) || !TryGetShip(console, station.Target, out var ship) || !OnRadar(console, station.Target))
            return "wg-radar-menu-station-lost";

        if (!Transform(console).Anchored || !this.IsPowered(console, EntityManager))
            return "wg-radar-menu-station-power";

        if (Unmanned(console, station, ship))
        {
            // Left to rest where it is, not adrift at the target's speed.
            if (TryComp<PhysicsComponent>(ship, out var hull) && TryComp<ShuttleComponent>(ship, out var drive))
                _shuttle.SetInertiaDampening(ship, hull, drive, Transform(ship), InertiaDampeningMode.Anchor);
            return "wg-radar-menu-station-unmanned";
        }

        if (station.ReleaseUntil is { } until)
        {
            if (HasComp<ShipSteererComponent>(console) && _timing.CurTime < until)
                return null;

            station.ReleaseUntil = null;
            _steering.Stop(console);
            SteerStation(console, station, ship);
            return null;
        }

        if (!TryComp<ShipSteererComponent>(console, out var steerer)
            || TryComp<PilotedShuttleComponent>(ship, out var piloted) && piloted.ActiveSources > 1)
            return "wg-radar-menu-station-cancelled";

        SetStationRange(console, steerer, station, ship);

        // In place it coasts beside a moving target and holds still by a resting one.
        if (steerer.Status == ShipSteeringStatus.InRange && TryComp<PhysicsComponent>(ship, out var body) && TryComp<ShuttleComponent>(ship, out var shuttle))
        {
            var resting = !TryComp<PhysicsComponent>(station.Target, out var other) || other.LinearVelocity.Length() < StationDrift;
            _shuttle.SetInertiaDampening(ship, body, shuttle, Transform(ship), resting ? InertiaDampeningMode.Dampen : InertiaDampeningMode.Off);
        }

        return null;
    }

    /// <summary>Whether nobody alive has been aboard, on another deck, on a ship docked to it or at its helm for a while.</summary>
    private bool Unmanned(EntityUid console, WGKeepStationComponent station, EntityUid ship)
    {
        var now = _timing.CurTime;
        if (now >= station.NextMannedCheck)
        {
            station.NextMannedCheck = now + MannedCheckGap;
            if (Manned(console, ship))
                station.LastManned = now;
        }

        return now - station.LastManned >= UnmannedTime;
    }

    private bool Manned(EntityUid console, EntityUid ship)
    {
        if (_ui.IsUiOpen(console, ShuttleConsoleUiKey.Key))
            return true;

        _stationDocked.Clear();
        _shuttle.GetAllDockedShuttlesIgnoringFTLLock(ship, _stationDocked);
        _stationDocked.Add(ship);
        if (_zLevels.TryGetGridNetwork(ship, out var decks))
            _stationDocked.UnionWith(decks.Comp.Grids);

        var players = EntityQueryEnumerator<ActorComponent, MobStateComponent, TransformComponent>();
        while (players.MoveNext(out _, out _, out var state, out var xform))
        {
            if (state.CurrentState != MobState.Dead && xform.GridUid is { } grid && _stationDocked.Contains(grid))
                return true;
        }

        return false;
    }

    /// <summary>Hands the helm's steering to the station: a band round the target, matched to its speed, clear of other hulls.</summary>
    private void SteerStation(EntityUid console, WGKeepStationComponent station, EntityUid ship)
    {
        var centre = TryComp<PhysicsComponent>(station.Target, out var body) ? body.LocalCenter : Vector2.Zero;
        if (_steering.Steer(console, new EntityCoordinates(station.Target, centre)) is not { } steerer)
            return;

        steerer.Mode = ShipSteeringMode.GoToRange;
        steerer.InRangeMaxSpeed = StationDrift;
        // The heading the ship had when asked, as the helm's own autopilot arrives with.
        steerer.InRangeRotation = _xform.GetWorldRotation(ship) + MathF.PI;
        steerer.AlwaysFaceTarget = false;
        steerer.MaxRotateRate = null;
        steerer.LeadingEnabled = true;
        steerer.AvoidCollisions = true;
        steerer.AvoidProjectiles = false;
        steerer.FinishOnCollide = false;
        steerer.NoFinish = false;
        steerer.Status = ShipSteeringStatus.Moving;
        SetStationRange(console, steerer, station, ship);
    }

    /// <summary>Works out the band again, as hulls grow and shrink, and which way the ship points: helm first until it is there.</summary>
    private void SetStationRange(EntityUid console, ShipSteererComponent steerer, WGKeepStationComponent station, EntityUid ship)
    {
        // The steering measures from the ship's origin to the target's centre of mass.
        var centre = TryComp<PhysicsComponent>(station.Target, out var body) ? body.LocalCenter : Vector2.Zero;
        var range = HullRadius(ship, Vector2.Zero) + HullRadius(station.Target, centre) + station.Distance;
        var slack = MathF.Max(MinStationSlack, station.Distance * StationSlack);
        steerer.Range = range;
        steerer.RangeTolerance = slack;

        var away = _xform.GetWorldPosition(ship) - _xform.ToMapCoordinates(steerer.Coordinates).Position;
        steerer.TargetRotation = away.Length() > range + slack ? HelmOffset(console, ship) : 0f;
    }

    /// <summary>Metres from a point on a hull to its farthest corner.</summary>
    private float HullRadius(EntityUid uid, Vector2 centre)
    {
        if (!TryComp<MapGridComponent>(uid, out var grid))
            return 0f;

        var box = grid.LocalAABB;
        return MathF.Max(MathF.Max((box.BottomLeft - centre).Length(), (box.BottomRight - centre).Length()),
            MathF.Max((box.TopLeft - centre).Length(), (box.TopRight - centre).Length()));
    }

    /// <summary>Whether the helm's radar shows a contact, so a ship that slips off it can't be tailed by the autopilot.</summary>
    private bool OnRadar(EntityUid console, EntityUid target)
    {
        if (!TryComp<IFFComponent>(target, out var iff))
            return true;

        return (iff.Flags & IFFFlags.Hide) == 0
               && ((iff.Flags & (IFFFlags.HideLabel | IFFFlags.HideLabelAlways)) == 0
                   || _detection.IsGridDetected(target, console) != DetectionLevel.Undetected);
    }

    /// <summary>A contact's name, unless it hides it.</summary>
    private string ContactName(EntityUid console, EntityUid target)
    {
        return TryComp<IFFComponent>(target, out var iff) && (iff.Flags & (IFFFlags.HideLabel | IFFFlags.HideLabelAlways)) != 0
            ? Loc.GetString("wg-radar-menu-contact-unknown")
            : Name(target);
    }

    /// <summary>Lets go of the controls if the helm is keeping station.</summary>
    private void EndStation(EntityUid console)
    {
        if (!HasComp<WGKeepStationComponent>(console))
            return;

        _steering.Stop(console);
        RemComp<WGKeepStationComponent>(console);
    }

    private void OnStationOtherAutopilot(Entity<WGKeepStationComponent> ent, ref ShuttleConsoleAutopilotPositionMessage args)
    {
        _steering.Stop(ent.Owner);
        RemCompDeferred<WGKeepStationComponent>(ent);
    }
}
