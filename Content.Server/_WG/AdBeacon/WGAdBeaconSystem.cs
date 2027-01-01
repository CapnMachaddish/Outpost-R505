using System.Numerics;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Systems;
using Content.Server._WG.Encounters.Systems;
using Content.Shared._Mono.Economy;
using Content.Shared._WG.AdBeacon;
using Content.Shared.GameTicking;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.AdBeacon;

/// <summary>Decides which ships get a beacon's advert, when and for how much, and hands it to a delivery channel.</summary>
public sealed partial class WGAdBeaconSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedCreditReceiverSystem _cash = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ShuttleConsoleSystem _consoles = default!;
    [Dependency] private WGPlayerShipSystem _playerShips = default!;

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(2);

    private readonly Dictionary<EntityUid, WGAdvertiserState> _advertisers = new();
    private readonly Dictionary<EntityUid, TimeSpan> _lastReceived = new();

    private readonly Dictionary<EntityUid, Entity<WGAdBeaconComponent>> _running = new();
    private readonly HashSet<EntityUid> _flownShips = new();
    private TimeSpan _nextCheck;
    private TimeSpan _cooldown;
    private TimeSpan _recipientGap;

    /// <summary>Delivers to ships. Without one, no ship is charged.</summary>
    public IWGAdChannel? ShipChannel;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        Subs.CVar(_cfg, WGAdBeaconCVars.Cooldown, value => _cooldown = TimeSpan.FromSeconds(value), true);
        Subs.CVar(_cfg, WGAdBeaconCVars.RecipientGap, value => _recipientGap = TimeSpan.FromSeconds(value), true);
        InitializeMachine();
        InitializeLimit();
        InitializeVisuals();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        CheckMovedBeacons();

        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + CheckInterval;
        Check();
        UpdateScreens();
        UpdateOpenWindows();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _advertisers.Clear();
        _lastReceived.Clear();
    }

    /// <summary>Switches a beacon on or off. Refuses to switch on an empty or loose one.</summary>
    public bool TrySetEnabled(Entity<WGAdBeaconComponent> beacon, bool enabled)
    {
        if (enabled && !beacon.Comp.Enabled && (!HasCash(beacon) || !Transform(beacon).Anchored))
            return false;

        beacon.Comp.Enabled = enabled;
        UpdateScreen(beacon);
        return true;
    }

    private bool HasCash(EntityUid beacon)
    {
        return _cash.GetCashBalance(beacon) > 0;
    }

    /// <summary>Who an advert counts as coming from: the ship, or on a station the beacon itself.</summary>
    public EntityUid GetAdvertiser(EntityUid grid, EntityUid beacon)
    {
        return _playerShips.IsStation(grid) ? beacon : grid;
    }

    private void Check()
    {
        var now = _timing.CurTime;

        FindRunningBeacons();
        UpdateVisits(now);
        ForgetOldDeliveries(now);

        if (_running.Count == 0)
            return;

        FindFlownShips();
        foreach (var (advertiser, beacon) in _running)
        {
            PlayToShips(advertiser, beacon, now);
        }
    }

    private void FindRunningBeacons()
    {
        _running.Clear();

        // Grid stasis pauses a beacon nobody is near, but ships far off are still in its range.
        var query = AllEntityQuery<WGAdBeaconComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var beacon, out var xform))
        {
            if (!beacon.Enabled ||
                !xform.Anchored ||
                xform.GridUid is not { } grid ||
                string.IsNullOrWhiteSpace(beacon.Text) ||
                !this.IsPowered(uid, EntityManager))
            {
                continue;
            }

            var advertiser = GetAdvertiser(grid, uid);
            if (!_running.TryAdd(advertiser, (uid, beacon)))
                continue;

            _advertisers.GetOrNew(advertiser).ShipRange = ClampShipRange(beacon.ShipRange);
        }
    }

    /// <summary>Follows known ships in and out of range, even while the beacon is off.</summary>
    private void UpdateVisits(TimeSpan now)
    {
        var leaveMultiplier = _cfg.GetCVar(WGAdBeaconCVars.LeaveMultiplier);

        foreach (var (advertiser, state) in _advertisers)
        {
            if (TerminatingOrDeleted(advertiser))
            {
                _advertisers.Remove(advertiser);
                continue;
            }

            foreach (var (ship, visit) in state.Visits)
            {
                var distance = GetDistance(advertiser, ship);

                if (visit.InRange && !(distance <= state.ShipRange * leaveMultiplier))
                    visit.Leave();
                else if (!visit.InRange && distance <= state.ShipRange)
                    visit.Return(now, _cooldown);

                if (!visit.InRange && !visit.OnCooldown(now, _cooldown))
                    state.Visits.Remove(ship);
            }

            if (state.Visits.Count == 0 && !_running.ContainsKey(advertiser))
                _advertisers.Remove(advertiser);
        }
    }

    private void ForgetOldDeliveries(TimeSpan now)
    {
        foreach (var ship in _lastReceived.Keys)
        {
            if (!ReceivedRecently(ship, now))
                _lastReceived.Remove(ship);
        }
    }

    private void FindFlownShips()
    {
        _flownShips.Clear();

        foreach (var pilot in GetAdPilots())
        {
            _flownShips.Add(pilot.Ship);
        }
    }

    /// <summary>Every player flying a ship from a helm whose own ship doesn't have Block Ads on.</summary>
    public IEnumerable<WGAdPilot> GetAdPilots()
    {
        var query = EntityQueryEnumerator<PilotComponent, ActorComponent>();
        while (query.MoveNext(out _, out var pilot, out var actor))
        {
            if (pilot.Console is not { } helm ||
                TerminatingOrDeleted(helm) ||
                _consoles.GetDroneConsole(helm) is not { } console ||
                Transform(console).GridUid is not { } ship ||
                HasComp<WGShipBlockAdsComponent>(Transform(helm).GridUid))
            {
                continue;
            }

            yield return new WGAdPilot(actor.PlayerSession, helm, ship);
        }
    }

    /// <summary>Whether an advert may carry its ship's name and coordinates. A ship hiding its label never does.</summary>
    public bool NamesShip(WGAdvert advert)
    {
        const IFFFlags hidden = IFFFlags.Hide | IFFFlags.HideLabel | IFFFlags.HideLabelAlways;
        return advert.ShowShip && !(TryComp<IFFComponent>(advert.Ship, out var iff) && (iff.Flags & hidden) != 0);
    }

    /// <summary>Where an advert says it comes from: the ship, or on a station the beacon.</summary>
    public Vector2 GetPosition(WGAdvert advert)
    {
        return _transform.GetWorldPosition(GetAdvertiser(advert.Ship, advert.Beacon));
    }

    private void PlayToShips(EntityUid advertiser, Entity<WGAdBeaconComponent> beacon, TimeSpan now)
    {
        if (ShipChannel is not { } channel || Transform(beacon).GridUid is not { } ownGrid)
            return;

        var state = _advertisers[advertiser];
        var advert = new WGAdvert(ownGrid, beacon, beacon.Comp.Text, beacon.Comp.ShowShip);

        foreach (var ship in _flownShips)
        {
            if (ship == ownGrid || IsCloaked(ship))
                continue;

            if (!TryPlay(advertiser, state, beacon, advert, ship, channel, now))
                return;
        }
    }

    /// <summary>Plays the advert to one ship if it is due and paid for. False once the beacon can't pay.</summary>
    private bool TryPlay(
        EntityUid advertiser,
        WGAdvertiserState state,
        Entity<WGAdBeaconComponent> beacon,
        WGAdvert advert,
        EntityUid ship,
        IWGAdChannel channel,
        TimeSpan now)
    {
        if (!CanAfford(beacon))
            return false;

        if (GetDistance(advertiser, ship) is not { } distance)
            return true;

        if (!state.Visits.TryGetValue(ship, out var visit))
        {
            if (!(distance <= state.ShipRange))
                return true;

            visit = new WGAdVisit();
            state.Visits.Add(ship, visit);
        }

        if (!visit.IsDue || ReceivedRecently(ship, now) || !channel.Reaches(ship))
            return true;

        var price = _cfg.GetCVar(WGAdBeaconCVars.Price);
        if (price > 0 && !_cash.TryCashPayment(beacon, price, out _))
            return false;

        visit.Play(now);
        _lastReceived[ship] = now;
        _sending.Add(beacon);
        channel.Deliver(advert, ship);
        return true;
    }

    /// <summary>Whether the cash covers one ship.</summary>
    private bool CanAfford(EntityUid beacon)
    {
        return _cash.GetCashBalance(beacon) >= _cfg.GetCVar(WGAdBeaconCVars.Price);
    }

    private bool ReceivedRecently(EntityUid ship, TimeSpan now)
    {
        return _lastReceived.TryGetValue(ship, out var last) && now - last < _recipientGap;
    }

    private bool IsCloaked(EntityUid grid)
    {
        return TryComp<IFFComponent>(grid, out var iff) && (iff.Flags & IFFFlags.Hide) != 0;
    }

    /// <summary>Metres from an advertiser to a ship. Null if on another map or gone.</summary>
    private float? GetDistance(EntityUid advertiser, EntityUid ship)
    {
        if (TerminatingOrDeleted(ship))
            return null;

        var map = Transform(advertiser).MapID;
        if (map == MapId.Nullspace || Transform(ship).MapID != map)
            return null;

        return Vector2.Distance(GetCentre(advertiser), GetCentre(ship));
    }

    /// <summary>A grid's middle, or where anything else is.</summary>
    private Vector2 GetCentre(EntityUid uid)
    {
        var local = TryComp<MapGridComponent>(uid, out var comp) ? comp.LocalAABB.Center : Vector2.Zero;
        return Vector2.Transform(local, _transform.GetWorldMatrix(uid));
    }
}

/// <summary>A player flying a ship. The helm is the console they use, which can be aboard another ship.</summary>
public readonly record struct WGAdPilot(ICommonSession Session, EntityUid Helm, EntityUid Ship);
