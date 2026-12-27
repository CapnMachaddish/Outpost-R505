using System.Linq;
using Content.Server._WG.Remade.Gifts;
using Content.Shared._Mono.NoDeconstruct;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Examine;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Xenoarchaeology.Artifact;
using Content.Shared.Xenoarchaeology.Artifact.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Contracts;

/// <summary>Mail runs, sweeps, buoys, pickets, clearing, repairs, downloads, inspections, salvage operations, departures and chains.</summary>
public sealed partial class WGContractSystem
{
    private static readonly ProtoId<DamageTypePrototype> OperationDamage = "Blunt";

    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private SharedXenoArtifactSystem _artifacts = default!;
    [Dependency] private Content.Shared.Mobs.Systems.MobStateSystem _mobState = default!;

    /// <summary>Metres between derelicts of a twin survey.</summary>
    private const float TwinSpread = 160f;

    /// <summary>Failed raider spawns before a picket's clock runs without them, and the wait between tries.</summary>
    private const int RaiderTries = 3;

    private static readonly TimeSpan RaiderRetry = TimeSpan.FromSeconds(30);

    /// <summary>Open space a picket's raiders need round where they arrive.</summary>
    private const float RaiderClearance = 200f;

    /// <summary>Least distance between two points of a sweep.</summary>
    private const float SweepSpacing = 800f;

    /// <summary>How long a follow-up offer waits for its crew.</summary>
    private static readonly TimeSpan FollowUpLifetime = TimeSpan.FromMinutes(15);

    /// <summary>How long a set buoy stays in space after its contract completes.</summary>
    private static readonly TimeSpan BuoyLifetime = TimeSpan.FromMinutes(30);

    /// <summary>Derelicts finished with (repaired, towed in) and set buoys, and when they go, once no one is aboard.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _departures = new();

    private void InitializeOperations()
    {
        SubscribeLocalEvent<WGContractInspectableComponent, GetVerbsEvent<AlternativeVerb>>(OnInspectVerbs);
        SubscribeLocalEvent<WGContractInspectableComponent, ExaminedEvent>(OnInspectExamined);
    }

    /// <summary>Rolls one of the second set of objectives; null if the objective is not one of them.</summary>
    private bool? TryRollOperation(WGContract contract, WGContractPrototype template, Dictionary<string, EntityUid> homes,
        EntityUid board, string boardTag)
    {
        switch (Objective(contract))
        {
            case WGContractMailRun mail:
            {
                var stations = homes.Values.Distinct().Where(s => s != board && OpenTo(s, boardTag, homes)).ToList();
                var count = _random.Next(mail.Stops.X, Math.Max(mail.Stops.X, mail.Stops.Y) + 1);
                if (stations.Count < mail.Stops.X)
                    return false;

                _random.Shuffle(stations);
                contract.Stops = stations.Take(count).ToList();
                contract.Count = contract.Stops.Count;
                var at = board;
                foreach (var stop in contract.Stops)
                {
                    contract.Distance += Distance(at, stop);
                    at = stop;
                }

                contract.Reward += mail.PerStop * contract.Count + DistancePay(mail.PerKilometre, contract.Distance);
                return true;
            }
            case WGContractSweep { Planet: { } roads } road:
                return RollRoadSweep(contract, road, roads);
            case WGContractSweep sweep:
                contract.Count = _random.Next(sweep.Points.X, Math.Max(sweep.Points.X, sweep.Points.Y) + 1);
                contract.Distance = (sweep.MinDistance + sweep.MaxDistance) / 2f;
                contract.Reward += sweep.PerPoint * contract.Count;
                return true;
            case WGContractDeploy deploy:
                if (!_proto.HasIndex(deploy.Buoy))
                    return false;

                contract.Count = _random.Next(deploy.Points.X, Math.Max(deploy.Points.X, deploy.Points.Y) + 1);
                contract.Distance = (deploy.MinDistance + deploy.MaxDistance) / 2f;
                contract.Reward += deploy.PerPoint * contract.Count;
                return true;
            case WGContractPicket picket:
            {
                var options = picket.Encounters.Where(id => _proto.HasIndex(id)).ToList();
                if (options.Count == 0 || !SiteAvailable(contract.Home, picket.MinDistance, picket.MaxDistance, picket.StationClearance, picket.LatticeClearance))
                    return false;

                contract.Encounter = _random.Pick(options);
                contract.Distance = (picket.MinDistance + picket.MaxDistance) / 2f;
                return true;
            }
            case WGContractConstruct construct:
                if (construct.Planet is not { } site || construct.Kits.Any(k => !_proto.HasIndex(k.Entity)) || !RollPlanet(contract, site))
                    return false;

                for (var i = 0; i < construct.Kits.Count; i++)
                {
                    var kit = construct.Kits[i];
                    contract.Goods.Add((i, _random.Next(kit.Count.X, Math.Max(kit.Count.X, kit.Count.Y) + 1)));
                }

                contract.Count = contract.Goods.Sum(g => g.Count);
                return true;
            case WGContractClear clear:
                if (!RollWreck(contract, clear.Wrecks, clear.MinDistance, clear.MaxDistance, clear.StationClearance))
                    return false;

                // Fixed when posted, so the board shows how many before anyone takes it.
                contract.Count = RollTargets(clear);
                return true;
            case WGContractHunt hunt:
            {
                if (PickQuarry(hunt) is not { } quarry)
                    return false;

                contract.Quarry = quarry;
                contract.QuarryBase = contract.Reward;
                contract.QuarryWorld = WorldOf(quarry);
                contract.Count = QuarryWorth(quarry, hunt);
                // Build adds the world's hazard pay.
                contract.Reward += hunt.PerWorth * contract.Count;
                return true;
            }
            case WGContractRepair repair:
                return RollWreck(contract, repair.Wrecks, repair.MinDistance, repair.MaxDistance, repair.StationClearance);
            case WGContractDownload download:
                return RollWreck(contract, download.Wrecks, download.MinDistance, download.MaxDistance, download.StationClearance);
            case WGContractInspect inspect:
                return RollWreck(contract, inspect.Wrecks, inspect.MinDistance, inspect.MaxDistance, inspect.StationClearance);
            case WGContractOperation operation:
                if (!operation.Anomalies.Any(id => _proto.HasIndex(id)) || !RollWreck(contract, operation.Wrecks,
                        operation.MinDistance, operation.MaxDistance, operation.StationClearance))
                    return false;

                contract.Destination = contract.Home;
                contract.Count = _random.Next(operation.Count.X, Math.Max(operation.Count.X, operation.Count.Y) + 1);
                return true;
        }

        return null;
    }

    /// <summary>A live quarry for a hunt that no other contract has bound, or null if none stands.</summary>
    private EntityUid? PickQuarry(WGContractHunt hunt)
    {
        if (!_factory.TryGetRegistration(hunt.Component, out var registration))
            return null;

        var bound = _contracts.Values.Select(c => c.Quarry).OfType<EntityUid>().ToHashSet();
        var options = EntityManager.GetAllComponents(registration.Type, includePaused: true)
            .Select(pair => pair.Uid)
            .Where(uid => !bound.Contains(uid) && !Cleared(uid) && RawWorth(uid) >= hunt.MinWorth)
            .ToList();
        return options.Count == 0 ? null : _random.Pick(options);
    }

    /// <summary>What a quarry reports it is worth, uncapped.</summary>
    private int RawWorth(EntityUid quarry)
    {
        var ev = new WGContractHuntWorthEvent(0);
        RaiseLocalEvent(quarry, ref ev);
        return ev.Worth;
    }

    /// <summary>What a quarry is worth to a hunt, from 1 to its most.</summary>
    private int QuarryWorth(EntityUid quarry, WGContractHunt hunt)
    {
        return Math.Clamp(RawWorth(quarry), 1, Math.Max(1, hunt.MaxWorth));
    }

    /// <summary>Whether an offered hunt's quarry has gone, or fallen below the hunt's least worth, before anyone took it.</summary>
    private bool QuarryLost(WGContract contract)
    {
        return Objective(contract) is WGContractHunt hunt
               && (contract.Quarry is not { } quarry || Cleared(quarry) || RawWorth(quarry) < hunt.MinWorth);
    }

    /// <summary>Sets a hunt's pay from what its quarry is worth now: while it is offered, and once more when taken.</summary>
    private void PriceHunt(WGContract contract)
    {
        if (Objective(contract) is not WGContractHunt hunt || contract.Quarry is not { } quarry
            || Cleared(quarry))
            return;

        // A built core rides its ship between worlds and space.
        contract.QuarryWorld = WorldOf(quarry);
        var worth = QuarryWorth(quarry, hunt);
        var reward = (int) Math.Round((contract.QuarryBase + hunt.PerWorth * worth) * HazardPay(contract) / 50.0) * 50;
        if (worth == contract.Count && reward == contract.Reward)
            return;

        contract.Count = worth;
        contract.Reward = reward;
        _dirty = true;
    }

    private int RollTargets(WGContractClear clear)
    {
        return _random.Next(clear.Targets.Count.X, Math.Max(clear.Targets.Count.X, clear.Targets.Count.Y) + 1);
    }

    private bool RollWreck(WGContract contract, List<Robust.Shared.Utility.ResPath> wrecks, float min, float max, float clearance)
    {
        if (Objective(contract).Planet is { } planet)
            return RollPlanet(contract, planet);

        // A crowded sector posts no wreck it couldn't place.
        if (wrecks.Count == 0 || !SiteAvailable(contract.Home, min, max, clearance))
            return false;

        contract.Wreck = _random.Pick(wrecks);
        contract.Distance = (min + max) / 2f;
        return true;
    }

    /// <summary>Puts one of the second set of objectives in the world; null if the objective is not one of them.</summary>
    private bool? TryStartOperation(WGContract contract, WGContractObjective objective, EntityUid board)
    {
        switch (objective)
        {
            case WGContractMailRun mail:
            {
                if (BoardDrop(board) is not { } coords)
                    return false;

                foreach (var stop in contract.Stops)
                {
                    var parcel = SpawnAttachedTo(mail.Package, coords);
                    Track(contract, parcel);
                    contract.ParcelStops[parcel] = stop;
                    _meta.SetEntityName(parcel, Loc.GetString("wg-contract-package-name", ("name", Name(parcel)),
                        ("destination", StationName(stop))));
                }

                return true;
            }
            case WGContractSweep { Planet: { } roads } road:
                return StartRoadSweep(contract, road, roads);
            case WGContractSweep sweep:
                return PickPoints(contract, sweep.MinDistance, sweep.MaxDistance);
            case WGContractDeploy deploy:
            {
                if (BoardDrop(board) is not { } coords || !PickPoints(contract, deploy.MinDistance, deploy.MaxDistance))
                    return false;

                for (var i = 0; i < contract.Count; i++)
                {
                    Track(contract, SpawnAttachedTo(deploy.Buoy, coords));
                }

                return true;
            }
            case WGContractPicket picket:
            {
                if (PickSite(contract, picket.MinDistance, picket.MaxDistance, picket.StationClearance) is not { } site)
                    return false;

                contract.Site = site;
                contract.Distance = SiteDistance(contract.Home, site);
                return true;
            }
            case WGContractConstruct construct:
            {
                // A chain's next link, or one taken on its world nearer the site than any board, comes down by pod.
                var site = LoadWreck(contract, 0f, 0f, 0f);
                var pod = site is { } ground && DropPodWanted(contract) ? LandDropPod(contract, ground) : null;
                var at = pod is { } landed ? Transform(landed).Coordinates : BoardDrop(board);
                if (site == null || at is not { } drop)
                {
                    DropWreck(contract);
                    return false;
                }

                foreach (var (line, count) in contract.Goods)
                {
                    for (var i = 0; i < count; i++)
                    {
                        var kit = SpawnAttachedTo(construct.Kits[line].Entity, drop);
                        Track(contract, kit);
                        if (pod is { } inside)
                            _entityStorage.Insert(kit, inside);
                    }
                }

                contract.Count = contract.Items.Count;
                if (contract.Count > 0)
                    return true;

                DropWreck(contract);
                return false;
            }
            case WGContractClear clear:
            {
                if (LoadWreck(contract, clear.MinDistance, clear.MaxDistance, clear.StationClearance) is not { } grid)
                    return false;

                // An offer saved before the count was rolled at posting has none yet.
                var count = contract.Count > 0 ? contract.Count : RollTargets(clear);
                // A den or nest in a closet would have nowhere to let anything out.
                for (var i = 0; i < count && FreeTile(grid, contract.SiteBounds, roomy: true) is { } tile; i++)
                {
                    contract.Targets.Add(SpawnAttachedTo(clear.Targets.Entity, tile));
                }

                if (contract.Targets.Count == 0)
                {
                    DropWreck(contract);
                    return false;
                }

                contract.Count = contract.Targets.Count;
                Infest(contract, grid, clear.Infestation);
                return true;
            }
            case WGContractHunt:
                // Its worth can fall below the hunt's least between offer refreshes.
                if (contract.Quarry is not { } prey || QuarryLost(contract))
                    return false;

                PriceHunt(contract);
                contract.Site = _transform.GetMapCoordinates(prey);
                return true;
            case WGContractRepair repair:
                return StartDevice(contract, repair.Device, repair.MinDistance, repair.MaxDistance, repair.StationClearance,
                    repair.Infestation, device =>
                    {
                        if (_proto.TryIndex(OperationDamage, out var blunt))
                            _damageable.TryChangeDamage(device, new DamageSpecifier(blunt, 80), ignoreResistances: true);
                    });
            case WGContractDownload download:
                return StartDevice(contract, download.Terminal, download.MinDistance, download.MaxDistance,
                    download.StationClearance, new List<WGContractSpawn>(), null);
            case WGContractInspect inspect:
                return StartDevice(contract, inspect.Cargo, inspect.MinDistance, inspect.MaxDistance, inspect.StationClearance,
                    inspect.Crew, cargo => EnsureComp<WGContractInspectableComponent>(cargo).Contract = contract.Id);
            case WGContractOperation operation:
            {
                if (LoadWreck(contract, operation.MinDistance, operation.MaxDistance, operation.StationClearance) is not { } grid
                    || FreeTile(grid, contract.SiteBounds) is not { } itemTile)
                {
                    DropWreck(contract);
                    return false;
                }

                Track(contract, SpawnAttachedTo(operation.Item, itemTile));
                PlaceAnomalies(contract, new List<Entity<MapGridComponent>> { grid }, operation.Anomalies);
                if (contract.Anomalies.Count < contract.Count)
                {
                    DropWreck(contract);
                    return false;
                }

                Infest(contract, grid, operation.Infestation);
                return true;
            }
        }

        return null;
    }

    /// <summary>Picks the contract's count of open-space points, spaced apart; the first is its site.</summary>
    private bool PickPoints(WGContract contract, float min, float max)
    {
        for (var attempt = 0; attempt < contract.Count * 6 && contract.Points.Count < contract.Count; attempt++)
        {
            if (PickSite(contract, min, max, PointClearance, quiet: true) is not { } point
                || contract.Points.Any(p => (p.Position - point.Position).Length() < SweepSpacing))
                continue;

            contract.Points.Add(point);
        }

        if (contract.Points.Count < contract.Count)
        {
            contract.Points.Clear();
            return false;
        }

        contract.Site = contract.Points[0];
        return true;
    }

    /// <summary>Loads a wreck with one device on it, recorded as the contract's target.</summary>
    private bool StartDevice(WGContract contract, Robust.Shared.Prototypes.EntProtoId device, float min, float max, float clearance,
        List<WGContractSpawn> infestation, Action<EntityUid>? setup)
    {
        if (LoadWreck(contract, min, max, clearance) is not { } grid || FreeTile(grid, contract.SiteBounds) is not { } tile)
        {
            DropWreck(contract);
            return false;
        }

        var placed = SpawnAttachedTo(device, tile);
        contract.Targets.Add(placed);
        setup?.Invoke(placed);
        Infest(contract, grid, infestation);
        return true;
    }

    /// <summary>Spreads a survey's anomalies over its derelicts in turn, each started at a safe severity.</summary>
    private void PlaceAnomalies(WGContract contract, List<Entity<MapGridComponent>> grids, List<Robust.Shared.Prototypes.EntProtoId> pool)
    {
        var anomalies = pool.Where(id => _proto.HasIndex(id)).ToList();
        for (var i = 0; i < contract.Count; i++)
        {
            if (FreeTile(grids[i % grids.Count], contract.SiteBounds) is not { } tile)
                break;

            var anomaly = SpawnAttachedTo(_random.Pick(anomalies), tile);
            if (TryComp<Content.Shared.Anomaly.Components.AnomalyComponent>(anomaly, out var comp) && comp.Severity > SurveyStartSeverity)
                _anomalies.ChangeAnomalySeverity(anomaly, SurveyStartSeverity - comp.Severity, comp);
            contract.Anomalies.Add(anomaly);
        }
    }

    /// <summary>Loads a survey's extra derelicts beside its first.</summary>
    private List<Entity<MapGridComponent>> LoadTwins(WGContract contract, Entity<MapGridComponent> first, int derelicts)
    {
        var grids = new List<Entity<MapGridComponent>> { first };
        if (contract.Site is not { } site || contract.Wreck is not { } wreck)
            return grids;

        for (var i = 1; i < derelicts; i++)
        {
            var offset = _random.NextAngle().ToVec() * TwinSpread;
            if (!_mapLoader.TryLoadGrid(site.MapId, wreck, out var twin, offset: site.Position + offset, rot: _random.NextAngle()))
                continue;

            _meta.SetEntityName(twin.Value.Owner, Loc.GetString("wg-contract-wreck-name", ("id", contract.Id)));
            EnsureComp<Content.Server._Mono.Cleanup.CleanupImmuneComponent>(twin.Value.Owner);
            EnsureComp<WGContractWreckComponent>(twin.Value.Owner);
            contract.ExtraWrecks.Add(twin.Value.Owner);
            grids.Add(twin.Value);
        }

        return grids;
    }

    /// <summary>Checks one of the second set of objectives; false if the objective is not one of them.</summary>
    private bool CheckOperation(WGContract contract, WGContractObjective objective)
    {
        switch (objective)
        {
            case WGContractMailRun:
                foreach (var (parcel, stop) in contract.ParcelStops)
                {
                    if (TerminatingOrDeleted(parcel) || !TryComp<WGContractItemComponent>(parcel, out var comp) || comp.Delivered
                        || !OnStation(parcel, stop))
                        continue;

                    comp.Delivered = true;
                    contract.Delivered++;
                    QueueDel(parcel);
                    _dirty = true;
                    if (contract.Delivered < contract.Count && contract.User is { } user)
                        Tell(new WGContractHolder(user, contract.Character), Loc.GetString("wg-contract-package-delivered",
                            ("title", Title(contract)), ("done", contract.Delivered), ("count", contract.Count)));
                }

                if (contract.Delivered >= contract.Count)
                    Complete(contract);
                return true;
            case WGContractSweep { Planet: not null } road:
                CheckRoadSweep(contract, road);
                return true;
            case WGContractSweep sweep:
            {
                var bodies = CrewBodies(contract);
                for (var i = 0; i < contract.Points.Count; i++)
                {
                    var point = contract.Points[i];
                    if (contract.Logged.Contains(i) || !bodies.Any(b => Near(b, point, sweep.Range)))
                        continue;

                    contract.Logged.Add(i);
                    _dirty = true;
                    if (contract.Logged.Count < contract.Points.Count && contract.User is { } user)
                        Tell(new WGContractHolder(user, contract.Character), Loc.GetString("wg-contract-point-logged",
                            ("title", Title(contract)), ("done", contract.Logged.Count), ("count", contract.Points.Count)));
                }

                if (contract.Logged.Count >= contract.Points.Count)
                    Complete(contract);
                return true;
            }
            case WGContractDeploy deploy:
            {
                foreach (var buoy in contract.Items)
                {
                    if (TerminatingOrDeleted(buoy) || !TryComp<WGContractItemComponent>(buoy, out var comp) || comp.Delivered
                        || !Adrift(buoy))
                        continue;

                    var at = _transform.GetMapCoordinates(buoy);
                    var point = Enumerable.Range(0, contract.Points.Count)
                        .FirstOrDefault(i => !contract.Logged.Contains(i) && contract.Points[i].MapId == at.MapId
                                             && (contract.Points[i].Position - at.Position).Length() <= deploy.Range, -1);
                    if (point < 0)
                        continue;

                    comp.Delivered = true;
                    contract.Logged.Add(point);
                    _dirty = true;
                    if (contract.Logged.Count < contract.Points.Count && contract.User is { } user)
                        Tell(new WGContractHolder(user, contract.Character), Loc.GetString("wg-contract-buoy-set",
                            ("title", Title(contract)), ("done", contract.Logged.Count), ("count", contract.Points.Count)));
                }

                if (contract.Logged.Count >= contract.Points.Count)
                    Complete(contract);
                return true;
            }
            case WGContractPicket picket:
            {
                if (contract.Site is not { } site || CrewBodies(contract).FirstOrDefault(b => Near(b, site, picket.Range)) is not { Valid: true } holding)
                    return true;

                // The clock waits for the raiders; a failed spawn is retried, and after three the point is held anyway.
                if (!contract.Started)
                {
                    if (_timing.CurTime < contract.NextWave)
                        return true;

                    if (!StartRaiders(contract, picket, site, holding) && ++contract.RaiderTries < RaiderTries)
                    {
                        contract.NextWave = _timing.CurTime + RaiderRetry;
                        return true;
                    }

                    contract.Started = true;
                    if (contract.User is { } user)
                        Tell(new WGContractHolder(user, contract.Character), Loc.GetString("wg-contract-picket-started",
                            ("title", Title(contract)), ("minutes", (int) Math.Ceiling(picket.Duration.TotalMinutes))));
                }

                contract.Progress += CheckInterval;
                _dirty = true;
                if (contract.Progress >= picket.Duration)
                    Complete(contract);
                return true;
            }
            case WGContractConstruct:
                foreach (var kit in contract.Items.ToList())
                {
                    if (TerminatingOrDeleted(kit) || !TryComp<WGContractItemComponent>(kit, out var item) || item.Delivered
                        || !SetDownOnSite(contract, kit) || !TryComp<WGContractKitComponent>(kit, out var unfold))
                        continue;

                    if (!KitTileClear(kit, out var tile))
                    {
                        if (unfold.BlockedAt != tile)
                            _popup.PopupEntity(Loc.GetString("wg-contract-kit-blocked"), kit, PopupType.Medium);
                        unfold.BlockedAt = tile;
                        continue;
                    }

                    item.Delivered = true;
                    contract.Delivered++;
                    _dirty = true;
                    var built = SpawnAttachedTo(unfold.Unfold, Transform(kit).Coordinates);
                    if (!Transform(built).Anchored)
                        _transform.AnchorEntity(built);
                    // Contract property: worthless to a buyer and not to be stripped for parts.
                    EnsureComp<WGNoResaleComponent>(built).Examine = "wg-contract-kit-noresale";
                    EnsureComp<NoDeconstructComponent>(built);
                    QueueDel(kit);
                    if (contract.Delivered < contract.Count && contract.User is { } user)
                        Tell(new WGContractHolder(user, contract.Character), Loc.GetString("wg-contract-kit-unfolded",
                            ("title", Title(contract)), ("done", contract.Delivered), ("count", contract.Count)));
                }

                if (contract.Count > 0 && contract.Delivered >= contract.Count)
                    Complete(contract);
                return true;
            case WGContractClear:
                if (contract.Targets.All(Cleared))
                    Complete(contract);
                else
                    BreedDens(contract);
                return true;
            case WGContractHunt:
                if (contract.Quarry is not { } quarry || Cleared(quarry))
                    Complete(contract);
                return true;
            case WGContractRepair repair:
            {
                if (contract.Targets.FirstOrDefault() is not { Valid: true } device || TerminatingOrDeleted(device))
                {
                    Fail(contract, "wg-contract-reason-device-lost");
                    return true;
                }

                if (Repaired(device))
                {
                    if (contract.WreckGrid is { } wreck)
                        _departures[wreck] = _timing.CurTime + repair.Departure;
                    Complete(contract);
                }

                return true;
            }
            case WGContractDownload download:
            {
                if (contract.Targets.FirstOrDefault() is not { Valid: true } terminal || TerminatingOrDeleted(terminal))
                {
                    Fail(contract, "wg-contract-reason-device-lost");
                    return true;
                }

                var at = _transform.GetMapCoordinates(terminal);
                if (!CrewBodies(contract).Any(b => Near(b, at, download.Range)))
                    return true;

                var now = _timing.CurTime;
                if (!contract.Started)
                {
                    contract.Started = true;
                    contract.NextWave = now;
                    if (contract.User is { } user)
                        Tell(new WGContractHolder(user, contract.Character), Loc.GetString("wg-contract-download-started",
                            ("title", Title(contract))));
                }

                contract.Progress += CheckInterval;
                _dirty = true;
                if (now >= contract.NextWave && SiteGrid(contract) is { } grid)
                {
                    contract.NextWave = now + download.WaveInterval;
                    Infest(contract, grid, download.Waves);
                    if (download.Planet is { } planet)
                        SpawnNatives(contract, grid, planet.WaveHostiles, _proto.Index(contract.Prototype).Tier, boss: false);
                }

                if (contract.Progress >= download.Duration)
                    Complete(contract);
                return true;
            }
            case WGContractInspect:
                if (contract.Targets.FirstOrDefault() is not { Valid: true } cargo || TerminatingOrDeleted(cargo))
                    Fail(contract, "wg-contract-reason-device-lost");
                return true;
            case WGContractOperation operation:
            {
                UpdateSurvey(contract);
                if (!contract.Recovered && contract.Items.FirstOrDefault() is { Valid: true } item && !TerminatingOrDeleted(item)
                    && OnStation(item, contract.Destination) && TryComp<WGContractItemComponent>(item, out var itemComp))
                {
                    itemComp.Delivered = true;
                    contract.Recovered = true;
                    QueueDel(item);
                    _dirty = true;
                }

                if (contract.WreckGrid is not { } hull || TerminatingOrDeleted(hull))
                {
                    if (!contract.Towed)
                    {
                        Fail(contract, "wg-contract-reason-hull-lost");
                        return true;
                    }
                }
                else if (!contract.Towed && TowGap(contract) is { } gap && gap <= operation.Range)
                {
                    contract.Towed = true;
                    _dirty = true;
                }

                if (contract.Anomalies.Any(a => !contract.Scanned.Contains(a) && TerminatingOrDeleted(a)))
                    Fail(contract, "wg-contract-reason-anomaly-collapsed");
                else if (contract.Recovered && contract.Towed && contract.Scanned.Count >= contract.Count)
                {
                    if (contract.WreckGrid is { } towed)
                        _departures[towed] = _timing.CurTime;
                    Complete(contract);
                }
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a buoy floats free in open space: not carried, packed or on any grid.</summary>
    private bool Adrift(EntityUid uid)
    {
        var xform = Transform(uid);
        return xform.GridUid == null && xform.ParentUid == xform.MapUid;
    }

    /// <summary>Sends a picket's raiders in from a random side of its point.</summary>
    private bool StartRaiders(WGContract contract, WGContractPicket picket, MapCoordinates site, EntityUid holding)
    {
        if (contract.Encounter is not { } id || !_proto.TryIndex(id, out var encounterProto))
            return false;

        var tier = _proto.Index(contract.Prototype).Tier;
        var crew = CrewBodies(contract);
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var from = new MapCoordinates(site.Position + _random.NextAngle().ToVec() * picket.RaiderDistance, site.MapId);
            if (!_scheduler.IsClearSpace(site.MapId, from.Position, RaiderClearance, 0f) || BystanderNear(from, crew)
                || !_encounters.TrySpawn(encounterProto, from, out var encounter, offBudget: true, tier: tier))
                continue;

            contract.EncounterEntity = encounter;
            SendRaiders(encounter, site, holding);
            return true;
        }

        Log.Warning($"Picket contract {contract.Id} could not start {id} near {site}.");
        return false;
    }

    /// <summary>Orders every raider ship at the crew's ship, or to the point when the crew holds it on foot.</summary>
    private void SendRaiders(EntityUid encounter, MapCoordinates site, EntityUid holding)
    {
        if (!TryComp<Content.Server._WG.Encounters.Components.WGEncounterComponent>(encounter, out var comp))
            return;

        var ship = Transform(holding).GridUid;
        foreach (var key in comp.Ships.Keys.ToList())
        {
            var orders = ship is { } target
                ? new List<WGCrewObjective>
                {
                    new() { Kind = WGCrewObjectiveKind.Attack, Target = GetNetEntity(target) },
                    new() { Kind = WGCrewObjectiveKind.Hold },
                }
                : new List<WGCrewObjective>
                {
                    new() { Kind = WGCrewObjectiveKind.GoTo, Position = site.Position, Range = 150f },
                    new() { Kind = WGCrewObjectiveKind.Hold },
                };
            _encounters.SetOrders((encounter, comp), key, orders);
        }
    }

    /// <summary>Sends a picket's surviving raiders away once the contract is over.</summary>
    private void WithdrawRaiders(WGContract contract)
    {
        if (Objective(contract) is WGContractPicket && contract.EncounterEntity is { } encounter
            && !TerminatingOrDeleted(encounter))
            _encounters.Resolve(encounter, WGEncounterResolution.Completed);
    }

    /// <summary>The next unlogged point of a sweep or a buoy run.</summary>
    private MapCoordinates? NextPoint(WGContract contract)
    {
        for (var i = 0; i < contract.Points.Count; i++)
        {
            if (!contract.Logged.Contains(i))
                return contract.Points[i];
        }

        return null;
    }

    /// <summary>How the board and app show one of the second set of objectives.</summary>
    private void ViewOperation(WGContract contract, WGContractObjective objective, WGContractView view, bool active)
    {
        var home = StationName(contract.Home);
        var km = Km(contract.Distance);
        switch (objective)
        {
            case WGContractMailRun:
            {
                view.Site = WGContractSite.Station;
                view.Location = Loc.GetString("wg-contract-location-mail", ("count", contract.Count), ("km", km));
                var delivered = contract.ParcelStops.Where(p => TerminatingOrDeleted(p.Key)
                                                                || CompOrNull<WGContractItemComponent>(p.Key)?.Delivered == true)
                    .Select(p => p.Value).ToHashSet();
                foreach (var stop in contract.Stops)
                {
                    view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-mail",
                        ("destination", StationName(stop))), active && delivered.Contains(stop)));
                }

                return;
            }
            case WGContractSweep { Planet: not null }:
                ViewRoadSweep(contract, view, active);
                return;
            case WGContractSweep:
            {
                view.Site = WGContractSite.Space;
                view.Location = Loc.GetString("wg-contract-location-sweep", ("home", home), ("count", contract.Count), ("km", km),
                    ("active", active));
                if (active && NextPoint(contract) is { } next)
                    view.Coordinates = next.Position;
                if (!active)
                {
                    view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-sweep-count",
                        ("count", contract.Count)), false));
                    return;
                }

                for (var i = 0; i < contract.Points.Count; i++)
                {
                    var p = contract.Points[i].Position;
                    view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-sweep",
                        ("x", (int) p.X), ("y", (int) p.Y)), contract.Logged.Contains(i)));
                }

                return;
            }
            case WGContractDeploy deploy:
            {
                view.Site = WGContractSite.Space;
                view.Location = Loc.GetString("wg-contract-location-deploy", ("home", home), ("count", contract.Count), ("km", km),
                    ("active", active));
                if (active && NextPoint(contract) is { } next)
                    view.Coordinates = next.Position;
                if (!active)
                {
                    view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-deploy-count",
                        ("count", contract.Count), ("item", _proto.Index(deploy.Buoy).Name)), false));
                    return;
                }

                for (var i = 0; i < contract.Points.Count; i++)
                {
                    var p = contract.Points[i].Position;
                    view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-deploy",
                        ("x", (int) p.X), ("y", (int) p.Y), ("range", (int) deploy.Range)), contract.Logged.Contains(i)));
                }

                return;
            }
            case WGContractPicket picket:
                view.Site = WGContractSite.Space;
                view.Location = Loc.GetString("wg-contract-location-picket", ("home", home), ("km", km), ("active", active));
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-picket",
                    ("range", (int) picket.Range), ("percent", (int) Math.Min(100, contract.Progress / picket.Duration * 100)),
                    ("minutes", (int) Math.Ceiling(picket.Duration.TotalMinutes))), false));
                break;
            case WGContractConstruct:
                view.Site = WGContractSite.Space;
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-construct",
                    ("count", contract.Count), ("done", contract.Delivered)), active && contract.Delivered >= contract.Count));
                break;
            case WGContractClear clear:
                view.Site = WGContractSite.Space;
                view.Location = Loc.GetString("wg-contract-location-derelict", ("home", home), ("km", km), ("active", active));
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString(clear.Objective ?? "wg-contract-objective-clear",
                    ("done", contract.Targets.Count(Cleared)), ("count", contract.Count),
                    ("planet", Objective(contract).Planet != null)), false));
                break;
            case WGContractHunt hunt:
            {
                view.Site = contract.QuarryWorld != null ? WGContractSite.Planet : WGContractSite.Space;
                var place = contract.Quarry is { } at && !TerminatingOrDeleted(at) && Transform(at).MapUid is { } map
                    ? Name(map)
                    : Loc.GetString("wg-contract-world-unknown");
                view.Location = Loc.GetString("wg-contract-location-hunt", ("place", place), ("active", active));
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString(hunt.Objective, ("worth", contract.Count)),
                    active && contract.Quarry is { } quarry && Cleared(quarry)));
                break;
            }
            case WGContractRepair:
            {
                view.Site = WGContractSite.Space;
                view.Location = Loc.GetString("wg-contract-location-derelict", ("home", home), ("km", km), ("active", active));
                var device = contract.Targets.FirstOrDefault();
                var whole = active && device.Valid && TryComp<DamageableComponent>(device, out var damage) && damage.TotalDamage <= 0;
                var powered = active && device.Valid && !TerminatingOrDeleted(device) && _itemSlots.GetItemOrNull(device, "cell_slot") != null;
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-repair-weld"), whole));
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-repair-cell"), powered));
                break;
            }
            case WGContractDownload download:
                view.Site = WGContractSite.Space;
                view.Location = Loc.GetString("wg-contract-location-derelict", ("home", home), ("km", km), ("active", active));
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-download",
                    ("percent", (int) Math.Min(100, contract.Progress / download.Duration * 100)),
                    ("minutes", (int) Math.Ceiling(download.Duration.TotalMinutes))), false));
                break;
            case WGContractInspect:
                view.Site = WGContractSite.Space;
                view.Location = Loc.GetString("wg-contract-location-derelict", ("home", home), ("km", km), ("active", active));
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-inspect"), false));
                break;
            case WGContractOperation operation:
                view.Site = WGContractSite.Space;
                view.Location = Loc.GetString("wg-contract-location-derelict", ("home", home), ("km", km), ("active", active));
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-survey",
                    ("done", contract.Scanned.Count), ("count", contract.Count), ("planet", false)), active && contract.Scanned.Count >= contract.Count));
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-return",
                    ("item", _proto.Index(operation.Item).Name), ("destination", home)), contract.Recovered));
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-tow",
                    ("destination", home), ("range", (int) operation.Range), ("gap", -1)), contract.Towed));
                break;
        }

        if (active && contract.Quarry is { } liveQuarry && !TerminatingOrDeleted(liveQuarry))
            view.Coordinates = _transform.GetWorldPosition(liveQuarry);
        else if (active && PlanetDevice(contract) is { } planetDevice)
            view.Coordinates = _transform.GetWorldPosition(planetDevice);
        else if (active && contract.WreckGrid is { } wreck && !TerminatingOrDeleted(wreck))
            view.Coordinates = _transform.GetWorldPosition(wreck);
        else if (active && contract.Site is { } site)
            view.Coordinates = site.Position;
    }

    /// <summary>Whether a broken device is whole again with a power cell fitted.</summary>
    private bool Repaired(EntityUid device)
    {
        return TryComp<DamageableComponent>(device, out var damage) && damage.TotalDamage <= 0
               && _itemSlots.GetItemOrNull(device, "cell_slot") != null;
    }

    /// <summary>The living bodies of the holder and their crewmates in the round.</summary>
    private List<EntityUid> CrewBodies(WGContract contract)
    {
        if (contract.User is not { } user)
            return new List<EntityUid>();

        var bodies = contract.Signatures is { } signed
            ? signed.Select(MobOf).OfType<EntityUid>().ToList()
            : _crews.CrewInRound(user).Select(m => m.Body).ToList();
        if (MobOf(new WGContractHolder(user, contract.Character)) is { } holder && !bodies.Contains(holder))
            bodies.Add(holder);
        return bodies.Where(b => _mobState.IsAlive(b)).ToList();
    }

    private bool Near(EntityUid body, MapCoordinates point, float range)
    {
        if (TerminatingOrDeleted(body))
            return false;

        var at = _transform.GetMapCoordinates(body);
        return at.MapId == point.MapId && (at.Position - point.Position).Length() <= range;
    }

    /// <summary>The verb that completes an inspection, for the holder's crew only.</summary>
    private void OnInspectVerbs(Entity<WGContractInspectableComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || InspectingContract(ent, args.User) is not { } contract)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-contract-inspect-verb"),
            Act = () => FinishInspection(ent, contract, user),
        });
    }

    /// <summary>Examining the cargo up close inspects it too, as the briefing asks.</summary>
    private void OnInspectExamined(Entity<WGContractInspectableComponent> ent, ref ExaminedEvent args)
    {
        // A ghost's examine counts as in range anywhere, so only the living inspect this way.
        if (args.IsInDetailsRange && !HasComp<Content.Shared.Ghost.GhostComponent>(args.Examiner)
            && InspectingContract(ent, args.Examiner) is { } contract)
            FinishInspection(ent, contract, args.Examiner);
    }

    /// <summary>The active contract a user's crew holds on this cargo, if any.</summary>
    private WGContract? InspectingContract(Entity<WGContractInspectableComponent> ent, EntityUid user)
    {
        if (!_contracts.TryGetValue(ent.Comp.Contract, out var contract)
            || contract.Status != WGContractStatus.Active || contract.User is not { } holder
            || !TryComp<ActorComponent>(user, out var actor) || !_crews.CrewMembers(holder).Contains(actor.PlayerSession.UserId)
            || contract.Signatures is { } signed && (HolderOf(user) is not { } who || !signed.Contains(who)))
            return null;

        return contract;
    }

    private void FinishInspection(Entity<WGContractInspectableComponent> ent, WGContract contract, EntityUid user)
    {
        _popup.PopupEntity(Loc.GetString("wg-contract-inspect-done"), ent, user);
        Complete(contract);
    }

    /// <summary>Repaired derelicts jump away once their time is up and no one is aboard.</summary>
    private void UpdateDepartures(TimeSpan now)
    {
        foreach (var (grid, when) in _departures.ToList())
        {
            if (TerminatingOrDeleted(grid))
            {
                _departures.Remove(grid);
                continue;
            }

            if (now < when || Occupied(grid))
                continue;

            _departures.Remove(grid);
            EntityManager.System<Content.Server._WG.Performance.WGGridDeleteSystem>().QueueDel(grid);
        }
    }

    /// <summary>Whether any player is standing on a grid.</summary>
    private bool Occupied(EntityUid grid)
    {
        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == grid)
                return true;
        }

        return false;
    }

    /// <summary>Pay added for a recovered artifact by its unlocked nodes.</summary>
    private int ArtifactBonus(WGContract contract)
    {
        if (Objective(contract) is not WGContractRecovery { PerUnlockedNode: > 0 } recovery
            || contract.Items.FirstOrDefault() is not { Valid: true } item || !TryComp<XenoArtifactComponent>(item, out var artifact))
            return 0;

        return recovery.PerUnlockedNode * _artifacts.GetAllNodes((item, artifact)).Count(n => !n.Comp.Locked);
    }

    /// <summary>Posts the next link of a chain for the crew that finished the last one.</summary>
    private void PostFollowUp(WGContractHolder holder, WGContractPrototype finished, (EntityUid? Ground, string? World, int? Index) site)
    {
        if (finished.FollowUp is not { } next || !_proto.TryIndex(next, out var template))
            return;

        (EntityUid Ground, string World, int Index)? held = template.Objective.Planet != null
                                                            && site is { Ground: { } ground, World: { } world, Index: { } index }
            ? (ground, world, index)
            : null;
        if (BoardStation() is not { } board || Build(template, ContractorHomes(), board, _timing.CurTime, held) is not { } offer)
        {
            Log.Warning($"Chain link {next} after {finished.ID} could not be posted for {holder.Character} ({holder.User}).");
            return;
        }

        // The roll kept the held site unless the template doesn't allow its world. A cavern link keeps only the world:
        // its chamber is under it, reached by the gate, so the surface site goes free.
        if (template.Objective.Planet is { Cavern: true })
            offer.PreferredSite = null;
        else if (held is { } keep && offer.PlanetGround == keep.Ground && offer.PreferredSite == keep.Index)
            HoldSite(offer, keep.Ground, keep.World, keep.Index);

        // An outpost's supply link is handed in on the world the chain built on.
        if (template.Objective is WGContractSupply { Outpost: true } && site.Ground is { } outpost)
            offer.TurnInGround = outpost;

        offer.ReservedFor = holder.User;
        offer.FollowUp = true;
        if (PrivateJob(offer))
            offer.ReservedCharacter = holder.Character;
        offer.Deadline = _timing.CurTime + FollowUpLifetime;
        _contracts[offer.Id] = offer;
        _dirty = true;
        Tell(holder, Loc.GetString(PrivateJob(offer) ? "wg-hollow-follow-up" : "wg-contract-follow-up",
            ("title", Title(offer)), ("minutes", (int) FollowUpLifetime.TotalMinutes)));
    }

    /// <summary>Whether a viewer may see an offer: anyone, unless it is held for another crew or, a story chapter, another character.</summary>
    private bool OfferedTo(WGContract contract, WGContractHolder? viewer)
    {
        if (contract.ReservedCharacter is { } character)
            return viewer is { } who && who.User == contract.ReservedFor && who.Character == character;

        return contract.ReservedFor is not { } reserved || viewer is { } holder && _crews.CrewMembers(reserved).Contains(holder.User);
    }
}
