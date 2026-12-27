using System.Linq;
using System.Numerics;
using Content.Server._WG.Drydock;
using Content.Server._WG.Encounters;
using Content.Server._WG.Encounters.Systems;
using Content.Server._Mono.Cleanup;
using Content.Server.Anomaly.Components;
using Content.Server.Storage.Components;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Encounters;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Anomaly;
using Content.Shared.Anomaly.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Construction.Components;
using Content.Shared.Examine;
using Content.Shared.Ghost;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Stacks;
using Content.Shared.Storage.Components;
using Content.Shared.Tag;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Contracts;

/// <summary>Rolling, starting, checking and clearing up each kind of objective.</summary>
public sealed partial class WGContractSystem
{
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private WGEncounterSchedulerSystem _scheduler = default!;
    [Dependency] private Content.Server._WG.Lattice.WGLatticeSystem _lattice = default!;
    [Dependency] private SharedAnomalySystem _anomalies = default!;
    [Dependency] private Content.Shared.Storage.EntitySystems.SharedEntityStorageSystem _entityStorage = default!;
    [Dependency] private SharedRoofSystem _roof = default!;

    /// <summary>How close a player must be to a wreck to keep it in the world once its contract ends.</summary>
    private const float WreckKeepRange = 300f;

    /// <summary>
    /// Tries at finding a site: the first half in the contract's own band, then each with the band widened by
    /// <see cref="SiteWidening"/>.
    /// </summary>
    private const int SitePasses = 8;

    private const float SiteWidening = 1.3f;

    /// <summary>Furthest a widened band reaches, as a multiple of its own far edge, so a site stays near where the board says.</summary>
    private const float MaxWidening = 1.6f;

    /// <summary>Open space a bounty or wreck needs round it.</summary>
    private const float SiteClearance = 250f;

    /// <summary>How far a site must be from every player, past the range any bounty target warns or opens fire at.</summary>
    public const float PlayerClearance = 2000f;

    /// <summary>How far ambushes and raiders come in from any player who isn't the contract's crew.</summary>
    public const float BystanderClearance = 1000f;

    /// <summary>How far an escort's rendezvous must be from any station.</summary>
    private const float EscortClearance = 800f;

    /// <summary>How far every space site keeps from a reality anchor, so a fight or a wreck never reaches one.</summary>
    public const float AnchorClearance = 2000f;

    /// <summary>Highest severity a survey's anomaly starts at, so it does not go critical before the survey team arrives.</summary>
    private const float SurveyStartSeverity = 0.3f;

    private void InitializeObjectives()
    {
        SubscribeLocalEvent<WGContractItemComponent, ComponentShutdown>(OnItemShutdown);
        SubscribeLocalEvent<WGContractItemComponent, ExaminedEvent>(OnItemExamined);
        SubscribeLocalEvent<WGContractItemComponent, StorageAfterCloseEvent>(OnCrateClosed);
        SubscribeLocalEvent<WGEncounterResolvedEvent>(OnEncounterResolved);
        InitializeOperations();
        InitializeParcels();
    }

    /// <summary>Fixes an offer's ends, counts and pay from its template. False if the round cannot give it.</summary>
    private bool TryRoll(WGContract contract, WGContractPrototype template, Dictionary<string, EntityUid> homes, EntityUid board)
    {
        var boardTag = _proto.Index(template.Contractor).Board;
        switch (Objective(contract))
        {
            case WGContractFence fence:
                contract.Count = fence.Count;
                return fence.Count > 0 && (!fence.Diversion || PickShipment(contract));
            case WGContractCourier courier:
            {
                var destinations = courier.Destinations;
                if (courier.HandDelivery)
                {
                    destinations = destinations.Where(id => homes.TryGetValue(id, out var port) && RecipientAt(contract, port)).ToList();
                    if (destinations.Count == 0)
                        return false;
                }

                if (EndStation(courier.From, contract.Home, board, destinations, homes, null, boardTag) is not { } from
                    || (template.ID == Introduction
                        ? homes.TryGetValue(Fixer, out var hollow) ? hollow : (EntityUid?) null
                        : EndStation(courier.To, contract.Home, board, destinations, homes, from, boardTag)) is not { } to
                    || from == to)
                    return false;

                contract.Origin = courier.From == WGContractEnd.Board || template.Contractor == Fixer ? null : from;
                contract.Destination = to;
                contract.Count = _random.Next(courier.Count.X, Math.Max(courier.Count.X, courier.Count.Y) + 1);
                contract.Distance = Distance(from, to);
                contract.Reward += courier.PerPackage * contract.Count + DistancePay(courier.PerKilometre, contract.Distance);
                return true;
            }
            case WGContractSupply supply:
            {
                if (supply.Goods.Count == 0 || supply.Planet is { } planet && !RollSupplyWorld(contract, planet))
                    return false;

                contract.Destination = contract.Home;
                var lines = Enumerable.Range(0, supply.Goods.Count).ToList();
                _random.Shuffle(lines);
                if (supply.Pick > 0)
                    lines = lines.Take(supply.Pick).OrderBy(i => i).ToList();
                else
                    lines.Sort();

                var value = 0.0;
                foreach (var line in lines)
                {
                    var goods = supply.Goods[line];
                    var count = _random.Next(goods.Count.X, Math.Max(goods.Count.X, goods.Count.Y) + 1);
                    contract.Goods.Add((line, count));
                    value += UnitValue(goods) * count;
                }

                contract.Distance = Distance(board, contract.Home);
                contract.Reward += (int) Math.Min(value * supply.Premium, supply.GoodsCap ?? template.Reward.Y)
                                   + DistancePay(supply.PerKilometre, contract.Distance);
                return true;
            }
            case WGContractBounty bounty:
            {
                var options = bounty.Encounters.Where(id => _proto.HasIndex(id)).ToList();
                if (options.Count == 0)
                    return false;

                if (!SiteAvailable(contract.Home, bounty.MinDistance, bounty.MaxDistance, bounty.StationClearance, bounty.LatticeClearance))
                    return false;

                contract.Encounter = _random.Pick(options);
                contract.Distance = (bounty.MinDistance + bounty.MaxDistance) / 2f;
                return true;
            }
            case WGContractRecovery recovery:
            {
                if (!_proto.HasIndex(recovery.Item) || !RollWreck(contract, recovery.Wrecks, recovery.MinDistance, recovery.MaxDistance, recovery.StationClearance))
                    return false;

                contract.Count = _random.Next(recovery.Count.X, Math.Max(recovery.Count.X, recovery.Count.Y) + 1);
                contract.Destination = recovery.To == WGContractEnd.Board ? board : contract.Home;
                contract.Distance = (recovery.MinDistance + recovery.MaxDistance) / 2f;
                return true;
            }
            case WGContractTow tow:
                contract.Destination = contract.Home;
                return RollWreck(contract, tow.Wrecks, tow.MinDistance, tow.MaxDistance, tow.StationClearance);
            case WGContractSurvey survey:
            {
                if (!survey.Anomalies.Any(id => _proto.HasIndex(id)) || !RollWreck(contract, survey.Wrecks, survey.MinDistance, survey.MaxDistance, survey.StationClearance))
                    return false;

                contract.Count = _random.Next(survey.Count.X, Math.Max(survey.Count.X, survey.Count.Y) + 1);
                contract.Reward += survey.PerAnomaly * contract.Count;
                return true;
            }
            case WGContractEscort escort:
            {
                var options = escort.Encounters.Where(id => _proto.HasIndex(id)).ToList();
                if (options.Count == 0
                    || EndStation(WGContractEnd.Other, contract.Home, board, escort.Destinations, homes, null, boardTag) is not { } to)
                    return false;

                contract.Encounter = _random.Pick(options);
                contract.Destination = to;
                contract.Distance = Distance(contract.Home, to);
                contract.Reward += DistancePay(escort.PerKilometre, contract.Distance);
                return true;
            }
        }

        if (TryRollOperation(contract, template, homes, board, boardTag) is { } rolled)
            return rolled;

        if (TryRollErrand(contract, template, board) is { } errand)
            return errand;

        Log.Error($"Contract {template.ID} has an objective the board cannot run: {Objective(contract).GetType().Name}.");
        return false;
    }

    /// <summary>Kilometres past this are not paid: every station is within about 12 km of Caelestinus.</summary>
    public const float MaxPaidKilometres = 12f;

    /// <summary>Pay for a run's distance, up to <see cref="MaxPaidKilometres"/>.</summary>
    public static int DistancePay(int perKilometre, float metres) =>
        (int) (perKilometre * Math.Min(metres / 1000f, MaxPaidKilometres));

    /// <summary>The station one end of a run is at; <paramref name="not"/> keeps the far end off the near one.</summary>
    private EntityUid? EndStation(WGContractEnd end, EntityUid home, EntityUid board, List<ProtoId<WGContractorPrototype>> others,
        Dictionary<string, EntityUid> homes, EntityUid? not, string boardTag)
    {
        switch (end)
        {
            case WGContractEnd.Contractor:
                return home;
            case WGContractEnd.Board:
                return board;
        }

        var candidates = (others.Count == 0 ? homes.Values : others.Where(id => homes.ContainsKey(id)).Select(id => homes[id]))
            .Where(station => station != home && station != not && OpenTo(station, boardTag, homes))
            .Distinct()
            .ToList();
        return candidates.Count == 0 ? null : _random.Pick(candidates);
    }

    /// <summary>Whether a station may end a run posted on a board: faction-only stations (Helios) take their own board's work alone.</summary>
    private bool OpenTo(EntityUid station, string boardTag, Dictionary<string, EntityUid> homes)
    {
        var boards = homes.Where(h => h.Value == station).Select(h => _proto.Index<WGContractorPrototype>(h.Key).Board).ToHashSet();
        return boards.Contains(WGContractBoards.Central) || boards.Contains(boardTag);
    }

    /// <summary>Market value of one of a supply line's goods.</summary>
    public double UnitValue(WGContractGoods goods)
    {
        if (goods.Value is { } value)
            return value;

        if (goods.Stack is { } stack && _proto.TryIndex(stack, out var stackProto)
            && _proto.TryIndex(stackProto.Spawn, out var single))
            return _pricing.GetEstimatedPrice(single);

        if (goods.Entity is { } entity && _proto.TryIndex(entity, out var entityProto))
            return _pricing.GetEstimatedPrice(entityProto);

        return 0;
    }

    /// <summary>What a supply line is called on the manifest.</summary>
    public string GoodsName(WGContractGoods goods)
    {
        if (goods.Name is { } name)
            return Loc.GetString(name);

        if (goods.Stack is { } stack && _proto.TryIndex(stack, out var stackProto))
            return Loc.GetString(stackProto.Name);

        if (goods.Entity is { } entity && _proto.TryIndex(entity, out var entityProto))
            return entityProto.Name;

        return goods.Tag?.Id ?? goods.Component ?? "?";
    }

    /// <summary>How many of a supply line an entity counts for: its stack size, or one.</summary>
    private int Matches(WGContractGoods goods, EntityUid uid)
    {
        if (goods.Stack is { } stack)
            return TryComp<StackComponent>(uid, out var stackComp) && stackComp.StackTypeId == stack ? stackComp.Count : 0;

        if (goods.Entity is { } entity)
        {
            if (MetaData(uid).EntityPrototype is not { } proto)
                return 0;

            if (proto.ID != entity && (goods.Exact || !_proto.EnumerateParents<EntityPrototype>(proto.ID).Any(parent => parent.ID == entity)
                && !SameFlatpack(entity, uid)))
                return 0;

            if (goods.Reagents is { } required)
            {
                if (goods.Solution == null || !_solutions.TryGetSolution(uid, goods.Solution, out _, out var contents))
                    return 0;

                foreach (var (reagent, amount) in required)
                {
                    if (contents.GetTotalPrototypeQuantity(reagent.Id) < amount)
                        return 0;
                }
            }

            return TryComp<StackComponent>(uid, out var count) ? count.Count : 1;
        }

        if (goods.Tag is { } tag && _tags.HasTag(uid, tag))
            return TryComp<StackComponent>(uid, out var count) ? count.Count : 1;

        if (goods.Component is { } component && _factory.TryGetRegistration(component, out var registration)
            && HasComp(uid, registration.Type))
            return TryComp<StackComponent>(uid, out var count) ? count.Count : 1;

        // Full only, so a magazine stripped to one round isn't worth a full one; practice and rubber rounds aren't ammunition.
        if (goods.Ammo && TryComp<BallisticAmmoProviderComponent>(uid, out var ammo) && ammo.Count >= ammo.Capacity
            && !HasComp<GunComponent>(uid) && !NonLethal(ammo))
            return 1;

        return 0;
    }

    /// <summary>
    /// Whether an entity is a flatpack that fills a line for a wanted flatpack. A flatpacker makes a base flatpack set
    /// to the machine, not the machine's own flatpack prototype. Salvaged hardware unpacks damaged, so it doesn't count.
    /// </summary>
    private bool SameFlatpack(EntProtoId wanted, EntityUid uid)
    {
        return TryComp<FlatpackComponent>(uid, out var pack) && pack.Entity is { } machine
               && !HasComp<WGSalvagedHardwareComponent>(uid)
               && FlatpackFits(wanted, machine);
    }

    /// <summary>
    /// Whether a flatpack of a machine fills a line for a wanted flatpack: the same machine, or a variant of it worth
    /// no less, such as a faction's thruster. A small thruster is a variant too, but cheaper, so it doesn't count.
    /// </summary>
    public bool FlatpackFits(EntProtoId wanted, EntProtoId machine)
    {
        if (!_proto.TryIndex(wanted, out var wantedProto)
            || !wantedProto.TryComp<FlatpackComponent>(out var wantedPack, _factory)
            || wantedPack.Entity is not { } target)
            return false;

        if (machine == target)
            return true;

        return _proto.TryIndex(machine, out var machineProto) && _proto.TryIndex(target, out var targetProto)
               && _proto.EnumerateParents<EntityPrototype>(machine).Any(parent => parent.ID == target)
               && _pricing.GetEstimatedPrice(machineProto) >= _pricing.GetEstimatedPrice(targetProto);
    }

    /// <summary>Rounds that fire a <c>WGNonLethalAmmo</c> projectile: practice, rubber and beanbag.</summary>
    private static readonly ProtoId<TagPrototype> NonLethalAmmo = "WGNonLethalAmmo";

    /// <summary>Whether a magazine or box holds any practice, rubber or beanbag rounds, loaded or still to spawn.</summary>
    private bool NonLethal(BallisticAmmoProviderComponent ammo)
    {
        if (ammo.UnspawnedCount > 0 && ammo.Proto is { } unspawned && NonLethalRound(unspawned))
            return true;

        foreach (var round in ammo.Container.ContainedEntities)
        {
            if (_tags.HasTag(round, NonLethalAmmo)
                || TryComp<CartridgeAmmoComponent>(round, out var cartridge) && NonLethalShot(cartridge.Prototype))
                return true;
        }

        return false;
    }

    private bool NonLethalRound(EntProtoId round)
    {
        return _proto.TryIndex(round, out var proto)
               && (proto.TryComp<TagComponent>(out var tags, _factory) && _tags.HasTag(tags, NonLethalAmmo)
                   || proto.TryComp<CartridgeAmmoComponent>(out var cartridge, _factory) && NonLethalShot(cartridge.Prototype));
    }

    private bool NonLethalShot(EntProtoId shot)
    {
        return _proto.TryIndex(shot, out var proto) && proto.TryComp<TagComponent>(out var tags, _factory)
               && _tags.HasTag(tags, NonLethalAmmo);
    }

    /// <summary>How much of each supply line a parcel or crate holds, in manifest order. An entity counts for the first line it fits.</summary>
    public List<int> Packed(WGContract contract, EntityUid crate)
    {
        var have = new List<int>(contract.Goods.Select(_ => 0));
        if (Objective(contract) is not WGContractSupply supply)
            return have;

        foreach (var uid in Contents(crate))
        {
            for (var i = 0; i < contract.Goods.Count; i++)
            {
                var count = Matches(supply.Goods[contract.Goods[i].Line], uid);
                if (count <= 0)
                    continue;

                have[i] += count;
                break;
            }
        }

        return have;
    }

    /// <summary>Puts a newly accepted contract's cargo or target in the world. False, leaving nothing behind, if it cannot.</summary>
    private bool TryStart(WGContract contract, EntityUid board)
    {
        var proto = _proto.Index(contract.Prototype);
        switch (Objective(contract))
        {
            case WGContractResponse:
                return contract.Prototype == WireRecovery
                    ? contract.User is { } responder && CanRecoverWire(contract, responder)
                    : Opponent(contract) is { Status: WGContractStatus.Active };
            case WGContractFence:
                return true;
            case WGContractCourier courier:
            {
                // Parcels share a tile; each freight crate takes the next clear one.
                for (var i = 0; i < contract.Count; i++)
                {
                    if ((contract.Origin is { } origin ? Anchor(origin) : BoardDrop(board)) is not { } coords)
                        return false;

                    var package = SpawnAttachedTo(courier.Package, coords);
                    if (PrivateJob(contract))
                        EnsureComp<Content.Shared.Contraband.ContrabandComponent>(package);
                    Track(contract, package);
                    _meta.SetEntityName(package, Loc.GetString("wg-contract-package-name", ("name", Name(package)),
                        ("destination", StationName(contract.Destination))));
                }

                return true;
            }
            case WGContractSupply supply:
            {
                if (BoardDrop(board) is not { } coords)
                    return false;

                var crate = SpawnAttachedTo(supply.Crate, coords);
                Track(contract, crate);
                _meta.SetEntityName(crate, Loc.GetString("wg-contract-crate-name", ("id", contract.Id),
                    ("destination", StationName(contract.Destination))));
                return true;
            }
            case WGContractBounty bounty:
            {
                if (contract.Encounter is not { } encounterId || !_proto.TryIndex(encounterId, out var encounterProto))
                    return false;

                for (var attempt = 0; attempt < 3; attempt++)
                {
                    if (PickSite(contract, bounty.MinDistance, bounty.MaxDistance, bounty.StationClearance) is not { } site)
                        continue;

                    if (!_encounters.TrySpawn(encounterProto, site, out var encounter, offBudget: true, tier: proto.Tier))
                    {
                        Log.Warning($"Bounty contract {contract.Id} could not start {encounterId} at {site}.");
                        continue;
                    }

                    contract.Site = site;
                    contract.Distance = SiteDistance(contract.Home, site);
                    contract.EncounterEntity = encounter;
                    return true;
                }

                return false;
            }
            case WGContractRecovery recovery:
            {
                if (LoadWreck(contract, recovery.MinDistance, recovery.MaxDistance, recovery.StationClearance) is not { } grid)
                    return false;

                for (var i = 0; i < Math.Max(1, contract.Count) && FreeTile(grid, contract.SiteBounds) is { } tile; i++)
                {
                    Track(contract, SpawnAttachedTo(recovery.Item, tile));
                }

                if (contract.Items.Count == 0)
                {
                    DropWreck(contract);
                    return false;
                }

                contract.Count = contract.Items.Count;
                Infest(contract, grid, recovery.Infestation);
                // On a world's surface, a beacon comes with the job to send the find up from the site instead.
                if (recovery.Planet is { Cavern: false } && BoardDrop(board) is { } gear)
                    HandBeacon(contract, gear);
                return true;
            }
            case WGContractTow tow:
            {
                if (LoadWreck(contract, tow.MinDistance, tow.MaxDistance, tow.StationClearance) is not { } grid)
                    return false;

                Infest(contract, grid, tow.Infestation);
                return true;
            }
            case WGContractSurvey survey:
            {
                if (LoadWreck(contract, survey.MinDistance, survey.MaxDistance, survey.StationClearance) is not { } grid)
                    return false;

                var grids = contract.PlanetSite != null ? new List<Entity<MapGridComponent>> { grid } : LoadTwins(contract, grid, survey.Derelicts);
                PlaceAnomalies(contract, grids, survey.Anomalies);
                if (contract.Anomalies.Count < contract.Count)
                {
                    DropWreck(contract);
                    return false;
                }

                foreach (var derelict in grids)
                {
                    Infest(contract, derelict, survey.Infestation);
                }

                return true;
            }
            case WGContractEscort escort:
            {
                if (contract.Encounter is not { } encounterId || !_proto.TryIndex(encounterId, out var encounterProto)
                    || contract.Destination is not { } destination
                    // Stops must be grids: a station entity fails the orders and the encounter removes itself.
                    || _station.GetLargestGrid(destination) is not { } stop)
                    return false;

                for (var attempt = 0; attempt < 3; attempt++)
                {
                    if (PickSite(contract, escort.MinDistance, escort.MaxDistance, EscortClearance) is not { } site
                        || !_encounters.TrySpawn(encounterProto, site, out var encounter, stops: new[] { stop }, offBudget: true,
                            tier: proto.Tier))
                        continue;

                    contract.Site = site;
                    contract.EncounterEntity = encounter;
                    return true;
                }

                return false;
            }
        }

        return TryStartOperation(contract, Objective(contract), board) ?? TryStartErrand(contract, Objective(contract), board) ?? false;
    }

    private void Track(WGContract contract, EntityUid item)
    {
        EnsureComp<WGContractItemComponent>(item).Contract = contract.Id;
        contract.Items.Add(item);
    }

    /// <summary>Loads a contract's wreck in open space near its contractor, named for the contract.</summary>
    private Entity<MapGridComponent>? LoadWreck(WGContract contract, float min, float max, float clearance)
    {
        var proto = _proto.Index(contract.Prototype);
        // A construct site is only somewhere to set kits down; no boss guards it.
        if (Objective(contract).Planet is { } planet)
            return ClaimSite(contract, planet, proto.Tier, boss: Objective(contract) is not WGContractConstruct);

        if (contract.Wreck is not { } wreck || PickSite(contract, min, max, clearance) is not { } site
            || !_mapLoader.TryLoadGrid(site.MapId, wreck, out var grid, offset: site.Position, rot: _random.NextAngle()))
            return null;

        contract.Site = site;
        contract.WreckGrid = grid.Value.Owner;
        _meta.SetEntityName(grid.Value.Owner, Loc.GetString("wg-contract-wreck-name", ("id", contract.Id)));
        // Grid cleanup would take an unlit wreck nobody is near while the crew is still on the way.
        EnsureComp<CleanupImmuneComponent>(grid.Value.Owner);
        EnsureComp<WGContractWreckComponent>(grid.Value.Owner);
        return grid.Value;
    }

    /// <summary>Deletes a wreck loaded for a contract that could not start.</summary>
    private void DropWreck(WGContract contract)
    {
        ReleaseSite(contract);
        if (contract.WreckGrid is { } wreck)
            QueueDel(wreck);

        foreach (var twin in contract.ExtraWrecks)
        {
            QueueDel(twin);
        }

        contract.WreckGrid = null;
        contract.ExtraWrecks.Clear();
        contract.Anomalies.Clear();
        contract.Targets.Clear();
    }

    /// <summary>Places hostile mobs on free tiles of a wreck or planet site.</summary>
    private void Infest(WGContract contract, Entity<MapGridComponent> grid, List<WGContractSpawn> infestation)
    {
        foreach (var spawn in infestation)
        {
            var count = _random.Next(spawn.Count.X, Math.Max(spawn.Count.X, spawn.Count.Y) + 1);
            for (var i = 0; i < count; i++)
            {
                if (contract.PlanetSite != null)
                    PlaceNative(contract, grid, spawn.Entity);
                else if (FreeTile(grid) is { } tile)
                    SpawnAttachedTo(spawn.Entity, tile);
            }
        }
    }

    /// <summary>Metres between a towed derelict's hull and its destination station's largest grid, or null if either is gone.</summary>
    public float? TowGap(WGContract contract)
    {
        if (contract.WreckGrid is not { } wreck || TerminatingOrDeleted(wreck) || !TryComp<MapGridComponent>(wreck, out var wreckGrid)
            || contract.Destination is not { } destination || _station.GetLargestGrid(destination) is not { } station
            || !TryComp<MapGridComponent>(station, out var stationGrid)
            || Transform(wreck).MapID != Transform(station).MapID)
            return null;

        var a = _transform.GetWorldMatrix(wreck).TransformBox(wreckGrid.LocalAABB);
        var b = _transform.GetWorldMatrix(station).TransformBox(stationGrid.LocalAABB);
        var dx = Math.Max(0f, Math.Max(a.Left - b.Right, b.Left - a.Right));
        var dy = Math.Max(0f, Math.Max(a.Bottom - b.Top, b.Bottom - a.Top));
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>Records survey anomalies any anomaly scanner has scanned, telling the holder of each new one.</summary>
    private void UpdateSurvey(WGContract contract)
    {
        var scanners = EntityQueryEnumerator<AnomalyScannerComponent>();
        while (scanners.MoveNext(out _, out var scanner))
        {
            if (scanner.ScannedAnomaly is not { } anomaly || !contract.Anomalies.Contains(anomaly) || !contract.Scanned.Add(anomaly))
                continue;

            _dirty = true;
            if (contract.Scanned.Count < contract.Count && contract.User is { } user)
            {
                Tell(new WGContractHolder(user, contract.Character), Loc.GetString("wg-contract-anomaly-surveyed",
                    ("title", Title(contract)), ("done", contract.Scanned.Count), ("count", contract.Count)));
            }
        }
    }

    /// <summary>Checks a live contract's objective and completes it once done.</summary>
    private void CheckObjective(WGContract contract)
    {
        var proto = _proto.Index(contract.Prototype);
        switch (Objective(contract))
        {
            case WGContractResponse:
                CheckResponse(contract);
                break;
            case WGContractFence:
                if (contract.Shipment != null && LostOpportunity(contract))
                    Void(contract, "wg-hollow-shipment-gone");
                break;
            case WGContractCourier courier:
                if (courier.HandDelivery && !CheckRecipients(contract))
                    break;

                foreach (var item in contract.Items)
                {
                    if (TerminatingOrDeleted(item) || !TryComp<WGContractItemComponent>(item, out var comp) || comp.Delivered
                        || !OnStation(item, contract.Destination)
                        || courier.HandDelivery && (contract.Destination is not { } port || !RecipientAt(contract, port, item)))
                        continue;

                    comp.Delivered = true;
                    contract.Delivered++;
                    QueueDel(item);
                    _dirty = true;
                    if (contract.Delivered < contract.Count && contract.User is { } user)
                    {
                        Tell(new WGContractHolder(user, contract.Character), Loc.GetString("wg-contract-package-delivered",
                            ("title", Title(contract)), ("done", contract.Delivered), ("count", contract.Count)));
                    }
                }

                if (contract.Delivered >= contract.Count)
                    Complete(contract);
                break;
            case WGContractSupply:
                if (contract.Items.FirstOrDefault() is { Valid: true } crate && Delivers(contract, crate))
                    Complete(contract);
                break;
            case WGContractBounty:
                if (contract.EncounterEntity is not { } encounter || TerminatingOrDeleted(encounter))
                    Void(contract, "wg-contract-reason-target-gone");
                break;
            case WGContractRecovery:
                foreach (var recovered in contract.Items)
                {
                    if (TerminatingOrDeleted(recovered) || !TryComp<WGContractItemComponent>(recovered, out var comp) || comp.Delivered
                        || !AtTurnIn(recovered, contract))
                        continue;

                    // Kept, not deleted, so an artifact's nodes can still be counted at completion.
                    comp.Delivered = true;
                    contract.Delivered++;
                    _dirty = true;
                    if (contract.Delivered < contract.Items.Count && contract.User is { } user)
                        Tell(new WGContractHolder(user, contract.Character), Loc.GetString("wg-contract-recovered-one",
                            ("title", Title(contract)), ("done", contract.Delivered), ("count", contract.Items.Count)));
                }

                if (contract.Items.Count > 0 && contract.Delivered >= contract.Items.Count)
                    Complete(contract);
                break;
            case WGContractTow tow:
                if (contract.WreckGrid is not { } towed || TerminatingOrDeleted(towed))
                    Fail(contract, "wg-contract-reason-hull-lost");
                else if (TowGap(contract) is { } gap && gap <= tow.Range)
                {
                    _departures[towed] = _timing.CurTime;
                    Complete(contract);
                }
                break;
            default:
                if (!CheckOperation(contract, Objective(contract)))
                    CheckErrand(contract, Objective(contract));
                break;
            case WGContractSurvey:
                UpdateSurvey(contract);
                if (contract.Scanned.Count >= contract.Count)
                    Complete(contract);
                else if (contract.Anomalies.Any(a => !contract.Scanned.Contains(a) && TerminatingOrDeleted(a)))
                    Fail(contract, "wg-contract-reason-anomaly-collapsed");
                break;
            case WGContractEscort escort:
                if (contract.EncounterEntity is not { } run || TerminatingOrDeleted(run))
                    Void(contract, "wg-contract-reason-target-gone");
                else if (EscortedShip(contract, escort) is not { } ship || TerminatingOrDeleted(ship.Grid))
                    Fail(contract, "wg-contract-reason-escort-lost");
                else if (ship.Surrendered)
                    Fail(contract, "wg-contract-reason-escort-surrendered");
                else if (ship.Flown || Arrived(ship, contract.Destination))
                    Complete(contract);
                break;
        }
    }

    /// <summary>Whether an escorted ship is docked to one of its destination station's grids.</summary>
    private bool Arrived(Encounters.Components.WGEncounterShipState ship, EntityUid? destination)
    {
        if (destination == null)
            return false;

        if (ship.Virtual)
            return _crewObjectives.TryGetQueue(ship.Grid, ship.Group, out var left) && left.All(order => order.Kind != WGCrewObjectiveKind.Dock);

        var docks = EntityQueryEnumerator<DockingComponent, TransformComponent>();
        while (docks.MoveNext(out _, out var dock, out var xform))
        {
            if (xform.GridUid == ship.Grid && dock.DockedWith is { } other && OnStation(other, destination))
                return true;
        }

        return false;
    }

    /// <summary>The ship an escort contract protects, if its encounter is still running.</summary>
    private Encounters.Components.WGEncounterShipState? EscortedShip(WGContract contract, WGContractEscort escort)
    {
        return contract.EncounterEntity is { } encounter && TryComp<Encounters.Components.WGEncounterComponent>(encounter, out var comp)
               && comp.Ships.TryGetValue(escort.Ship, out var ship)
            ? ship
            : null;
    }

    /// <summary>Whether a supply parcel, or a closed crate, is on its station with the whole manifest inside.</summary>
    private bool Delivers(WGContract contract, EntityUid crate)
    {
        if (TerminatingOrDeleted(crate) || TryComp<EntityStorageComponent>(crate, out var storage) && storage.Open
            || !AtTurnIn(crate, contract))
            return false;

        var have = Packed(contract, crate);
        return contract.Goods.Select((line, i) => have[i] >= line.Count).All(met => met);
    }

    /// <summary>Takes back what a contract put in the world once it ends.</summary>
    private void Cleanup(WGContract contract)
    {
        var proto = _proto.Index(contract.Prototype);
        foreach (var item in contract.Items)
        {
            if (TerminatingOrDeleted(item) || !TryComp<WGContractItemComponent>(item, out var comp))
                continue;

            var set = comp.Delivered;
            comp.Delivered = true;
            // An undelivered parcel gives its goods back; an undelivered crate is the holder's to keep.
            if (Objective(contract) is WGContractSupply && contract.Status != WGContractStatus.Completed
                && HasComp<WGContractParcelComponent>(item))
            {
                SpillParcel(item);
                QueueDel(item);
                continue;
            }

            if (Objective(contract) is WGContractSupply && contract.Status != WGContractStatus.Completed)
            {
                RemComp<WGContractItemComponent>(item);
                _meta.SetEntityName(item, Loc.GetString("wg-contract-crate-void-name"));
                continue;
            }

            if (Objective(contract) is WGContractSupply)
                TakeDelivery(contract, item);

            if (Objective(contract) is WGContractDeploy && set && contract.Status == WGContractStatus.Completed)
            {
                RemComp<WGContractItemComponent>(item);
                _departures[item] = _timing.CurTime + BuoyLifetime;
                continue;
            }

            QueueDel(item);
        }

        contract.Items.Clear();
        if (contract.Beacon is { } beacon && !TerminatingOrDeleted(beacon))
            QueueDel(beacon);

        contract.Beacon = null;
        ReleaseRoad(contract);
        ReleaseSite(contract);
        ReleaseHeld(contract);
        contract.Anomalies.Clear();
        ClearMarkers(contract);
        WithdrawRaiders(contract);
        CleanupDepth(contract);
        ReleasePests(contract);
        foreach (var twin in contract.ExtraWrecks)
        {
            if (!TerminatingOrDeleted(twin))
                LetGo(twin);
        }

        if (contract.WreckGrid is { } wreck && !TerminatingOrDeleted(wreck))
            LetGo(wreck);
    }

    /// <summary>Deletes a finished contract's wreck unless a player is near; one kept goes back to grid cleanup.</summary>
    private void LetGo(EntityUid wreck)
    {
        if (PlayerNear(wreck, WreckKeepRange))
            RemComp<CleanupImmuneComponent>(wreck);
        else
            QueueDel(wreck);
    }

    /// <summary>Takes a delivered parcel's or crate's manifest goods and puts everything else, players above all, out beside it.</summary>
    private void TakeDelivery(WGContract contract, EntityUid crate)
    {
        if (Objective(contract) is not WGContractSupply supply)
            return;

        var needed = contract.Goods.Select(g => g.Count).ToList();
        var faction = contract.Destination is { } station && HousesFaction(station) ? station : (EntityUid?) null;
        var companies = faction is { } receiving ? ReceivingCompanies(receiving, contract) : null;
        // A member supplying their own faction could take goods back out of its receiving crate and deliver them again,
        // so only what its silo takes reaches the faction; the rest is used up.
        var ownFaction = companies != null && contract.Company is { } own && companies.Any(c => c.Id == own);
        // A contractor that stocks its station's silo puts the materials there, faction station or not.
        var stockAt = _proto.Index(_proto.Index(contract.Prototype).Contractor).StockSilo ? contract.Destination : null;
        EntityUid? received = null;
        foreach (var uid in Contents(crate).ToList())
        {
            if (HasComp<MobStateComponent>(uid) || HasComp<MindContainerComponent>(uid))
                continue;

            for (var i = 0; i < needed.Count; i++)
            {
                if (needed[i] <= 0 || Matches(supply.Goods[contract.Goods[i].Line], uid) is not (> 0 and var count))
                    continue;

                needed[i] -= count;
                if (stockAt is { } silo && Stock(silo, uid))
                    break;

                if (faction is not { } home || ownFaction && !Stock(home, uid))
                    Del(uid);
                else if (!ownFaction)
                    Receive(home, uid, companies!, ref received);
                break;
            }
        }

        if (HasComp<EntityStorageComponent>(crate))
            _entityStorage.EmptyContents(crate);
        else
            SpillParcel(crate);
    }

    private void OnItemShutdown(Entity<WGContractItemComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Delivered || !_contracts.TryGetValue(ent.Comp.Contract, out var contract)
            || contract.Status != WGContractStatus.Active)
            return;

        contract.Items.Remove(ent);
        Fail(contract, "wg-contract-reason-lost");
    }

    private void OnItemExamined(Entity<WGContractItemComponent> ent, ref ExaminedEvent args)
    {
        if (!_contracts.TryGetValue(ent.Comp.Contract, out var contract) || contract.Status != WGContractStatus.Active)
            return;

        using (args.PushGroup(nameof(WGContractItemComponent)))
        {
            if (contract.PlanetGround != null && contract.Destination == null)
            {
                var (site, world) = PlanetNames(contract);
                args.PushMarkup(Loc.GetString("wg-contract-item-examine-site", ("id", contract.Id), ("title", Title(contract)),
                    ("site", site), ("world", world), ("holder", ShownName(contract.Character))));
            }
            else if (Objective(contract) is WGContractErrand && contract.Pad is { } pad && contract.Destination is { } padStation)
                args.PushMarkup(Loc.GetString("wg-contract-item-examine-errand", ("id", contract.Id), ("title", Title(contract)),
                    ("place", PadPlace(pad, padStation)), ("holder", ShownName(contract.Character))));
            else
                args.PushMarkup(Loc.GetString("wg-contract-item-examine", ("id", contract.Id), ("title", Title(contract)),
                    ("destination", StationName(contract.Destination)), ("holder", ShownName(contract.Character))));
            if (FootBearing(contract, args.Examiner) is { } bearing)
                args.PushMarkup(bearing);
            if (Objective(contract) is not WGContractSupply supply)
                return;

            var have = Packed(contract, ent);
            for (var i = 0; i < contract.Goods.Count; i++)
            {
                var (line, count) = contract.Goods[i];
                args.PushMarkup(Loc.GetString("wg-contract-crate-line", ("name", GoodsName(supply.Goods[line])),
                    ("have", Math.Min(have[i], count)), ("count", count), ("done", have[i] >= count)));
            }
        }
    }

    /// <summary>A supply crate closed on its station says what it still lacks, or is taken.</summary>
    private void OnCrateClosed(Entity<WGContractItemComponent> ent, ref StorageAfterCloseEvent args)
    {
        if (!_contracts.TryGetValue(ent.Comp.Contract, out var contract) || contract.Status != WGContractStatus.Active
            || Objective(contract) is not WGContractSupply supply
            || !AtTurnIn(ent, contract))
            return;

        if (Delivers(contract, ent))
        {
            Complete(contract);
            return;
        }

        var have = Packed(contract, ent);
        var missing = contract.Goods
            .Select((line, i) => (line, have: have[i]))
            .Where(entry => entry.have < entry.line.Count)
            .Select(entry => Loc.GetString("wg-contract-crate-missing-line", ("name", GoodsName(supply.Goods[entry.line.Line])),
                ("count", entry.line.Count - entry.have)));
        _popup.PopupEntity(Loc.GetString("wg-contract-crate-short", ("missing", string.Join(", ", missing))), ent);
    }

    private void OnEncounterResolved(ref WGEncounterResolvedEvent args)
    {
        if (args.Resolution == WGEncounterResolution.Destroyed)
            CheckConvoyLoss(args.Encounter);

        var encounter = args.Encounter;
        var contract = _contracts.Values.FirstOrDefault(c => c.EncounterEntity == encounter && c.Status == WGContractStatus.Active);
        if (contract == null)
            return;

        if (Objective(contract) is WGContractEscort escort)
        {
            // A surrender ends the run too, and is the escort's failure, not the target leaving.
            if (EscortedShip(contract, escort) is { Surrendered: true })
                Fail(contract, "wg-contract-reason-escort-surrendered");
            else if (args.Resolution == WGEncounterResolution.Ended)
                Void(contract, "wg-contract-reason-target-gone");
            else if (EscortedShip(contract, escort) is { } ship && !TerminatingOrDeleted(ship.Grid)
                     && (ship.Flown || Arrived(ship, contract.Destination)))
                Complete(contract);
            else if (args.Resolution is WGEncounterResolution.Destroyed or WGEncounterResolution.Expired)
                Fail(contract, "wg-contract-reason-escort-lost");
            return;
        }

        // Destroying a picket's raiders completes it; their leaving doesn't.
        if (Objective(contract) is WGContractPicket)
        {
            if (args.Resolution == WGEncounterResolution.Destroyed)
                Complete(contract);
            return;
        }

        switch (args.Resolution)
        {
            case WGEncounterResolution.Destroyed:
                Complete(contract);
                break;
            case WGEncounterResolution.Expired:
            case WGEncounterResolution.Completed:
                Fail(contract, "wg-contract-reason-escaped");
                break;
            default:
                Void(contract, "wg-contract-reason-target-gone");
                break;
        }
    }

    /// <summary>Whether an entity is aboard one of a station's grids, carried or not.</summary>
    private bool OnStation(EntityUid uid, EntityUid? station)
    {
        return station != null && _station.GetOwningStation(uid) == station;
    }

    private bool PlayerNear(EntityUid uid, float range)
    {
        return PlayerNear(_transform.GetMapCoordinates(uid), range, ghosts: true);
    }

    /// <summary>Whether a player is within range of a point; ghosts count only if asked, the dead only unless asked.</summary>
    private bool PlayerNear(MapCoordinates at, float range, bool ghosts = false, bool living = false)
    {
        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var player, out _, out var xform))
        {
            if (!ghosts && HasComp<GhostComponent>(player) || living && _mobState.IsDead(player))
                continue;

            if (xform.MapID == at.MapId && (_transform.GetWorldPosition(xform) - at.Position).Length() <= range)
                return true;
        }

        return false;
    }

    /// <summary>Whether a living player near a point is neither one of the crew nor aboard a grid any of them stands on.</summary>
    private bool BystanderNear(MapCoordinates at, List<EntityUid> crew)
    {
        var crewGrids = new HashSet<EntityUid>();
        foreach (var body in crew)
        {
            if (Transform(body).GridUid is { } grid)
                crewGrids.Add(grid);
        }

        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var player, out _, out var xform))
        {
            if (xform.MapID != at.MapId || crew.Contains(player) || xform.GridUid is { } grid && crewGrids.Contains(grid)
                || HasComp<GhostComponent>(player) || _mobState.IsDead(player))
                continue;

            if ((_transform.GetWorldPosition(xform) - at.Position).Length() <= BystanderClearance)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Open space at a distance from a station, clear of grids, stations, gravity wells, reality anchors and players;
    /// a crowded band is tried again, then widened.
    /// </summary>
    private MapCoordinates? PickSite(EntityUid station, float min, float max, float clearance, bool quiet = false)
    {
        return PickSite(station, min, max, clearance, 0f, false, quiet, null);
    }

    /// <summary>As above, outside the Lattice's ring by <paramref name="lattice"/>; <paramref name="spaced"/> keeps apart from other work until the band widens.</summary>
    private MapCoordinates? PickSite(EntityUid station, float min, float max, float clearance, float lattice, bool spaced, bool quiet,
        WGContract? apart)
    {
        if (_station.GetLargestGrid(station) is not { } grid)
            return null;

        GatherSiteObstacles();
        var centre = _transform.GetMapCoordinates(grid);
        var far = Math.Max(min, max);
        for (var pass = 0; pass < SitePasses; pass++)
        {
            var apartNow = spaced && pass < SitePasses / 4;
            for (var attempt = 0; attempt < 40; attempt++)
            {
                var point = centre.Position + _random.NextAngle().ToVec() * _random.NextFloat(min, far);
                if (ClearSite(centre.MapId, point, clearance, lattice, apartNow, apart))
                    return new MapCoordinates(point, centre.MapId);
            }

            if (pass + 1 >= SitePasses / 2)
                far = Math.Min(far * SiteWidening, Math.Max(min, max) * MaxWidening);
        }

        if (!quiet)
            Log.Warning($"No clear contract site {min}-{max} m from {ToPrettyString(station)}.");
        return null;
    }

    /// <summary>Whether a hostile site can be found now, so a crowded sector posts no bounty it couldn't start.</summary>
    private bool SiteAvailable(EntityUid station, float min, float max, float clearance, float lattice = 0f)
    {
        // One search per band per tick; a crowded sector otherwise pays the full search for every offer it rolls.
        if (_siteChecksTick != _timing.CurTick)
        {
            _siteChecks.Clear();
            _siteChecksTick = _timing.CurTick;
        }

        var key = (station, min, max, clearance, lattice);
        if (!_siteChecks.TryGetValue(key, out var found))
        {
            found = PickSite(station, min, max, clearance, lattice, false, quiet: true, null) != null;
            _siteChecks[key] = found;
        }

        return found;
    }

    private readonly Dictionary<(EntityUid, float, float, float, float), bool> _siteChecks = new();
    private Robust.Shared.Timing.GameTick _siteChecksTick;

    /// <summary>Metres from a station's largest grid to a site.</summary>
    private float SiteDistance(EntityUid station, MapCoordinates site)
    {
        return _station.GetLargestGrid(station) is { } grid
            ? (_transform.GetMapCoordinates(grid).Position - site.Position).Length()
            : 0f;
    }

    /// <summary>
    /// A random reachable walkable tile of a wreck or site. On a planet site the roof comes first: floor under the site's
    /// roofs, then floor beside its buildings, then the open ground, and within each of those, floor clear of tables and
    /// machines before cluttered floor. A wreck takes clear floor before cluttered. With <paramref name="near"/>, a tile a
    /// short walk from that tile instead. With <paramref name="roomy"/>, one with clear floor beside it where there is any.
    /// </summary>
    private EntityCoordinates? FreeTile(Entity<MapGridComponent> grid, Box2i? bounds = null, Vector2i? near = null, bool roomy = false)
    {
        var scan = ScanTiles(grid, bounds);

        // A cramped wreck may have no clear floor.
        if (scan.Walkable.Count == 0)
            return null;

        var picked = near is { } focus
            ? PickNear(scan.Clear.Count > 0 ? scan.Clear.ToList() : scan.Walkable, focus)
            : PickRanked(scan, roomy);
        scan.Clear.Remove(picked);
        if (scan.Walkable.Count > 1)
            scan.Walkable.Remove(picked);
        return _map.GridTileToLocal(grid, grid.Comp, picked);
    }

    /// <summary>Tiles under a roof rank 0, tiles within this many of one rank 1, the rest of a site 2.</summary>
    private const int BesideRoof = 6;

    /// <summary>How far from an objective, in tiles, natives and waves are set down: out of arm's reach, within sight.</summary>
    private const int NativeMin = 6;

    private const int NativeMax = 16;

    /// <summary>The tick's scan of a wreck or site: its reachable floor, the floor clear of cargo blockers and each tile's rank.</summary>
    private sealed class FreeTileScan
    {
        public EntityUid Grid;
        public Box2i? Bounds;
        public Robust.Shared.Timing.GameTick Tick;
        public readonly List<Vector2i> Walkable = new();
        public readonly HashSet<Vector2i> Clear = new();
        public readonly Dictionary<Vector2i, int> Rank = new();
    }

    private FreeTileScan? _freeTiles;

    /// <summary>Scans a wreck or site once a tick; spawns in the same tick share it, each taking its own tile.</summary>
    private FreeTileScan ScanTiles(Entity<MapGridComponent> grid, Box2i? bounds)
    {
        if (_freeTiles is { } cached && cached.Grid == grid.Owner && cached.Bounds == bounds && cached.Tick == _timing.CurTick)
            return cached;

        var cache = new FreeTileScan { Grid = grid.Owner, Bounds = bounds, Tick = _timing.CurTick };
        var walkable = new HashSet<Vector2i>();
        var doors = new HashSet<Vector2i>();
        var roofed = new HashSet<Vector2i>();
        var roof = bounds != null ? CompOrNull<RoofComponent>(grid) : null;
        foreach (var tile in SiteTiles(grid, bounds))
        {
            if (_turf.IsSpace(tile))
                continue;

            if (roof != null && _roof.IsRooved((grid.Owner, grid.Comp, roof), tile.GridIndices))
                roofed.Add(tile.GridIndices);

            if (_turf.IsTileBlocked(grid, tile.GridIndices, CollisionGroup.Impassable, grid.Comp))
            {
                if (HasDoor(grid, tile.GridIndices))
                    doors.Add(tile.GridIndices);
                continue;
            }

            walkable.Add(tile.GridIndices);
        }

        var beside = Beside(roofed);
        foreach (var index in Reachable(walkable, doors, bounds))
        {
            cache.Walkable.Add(index);
            if (!_turf.IsTileBlocked(grid, index, CargoBlockers, grid.Comp))
                cache.Clear.Add(index);
            if (bounds != null)
                cache.Rank[index] = roofed.Contains(index) ? 0 : beside.Contains(index) ? 1 : 2;
        }

        _freeTiles = cache;
        return cache;
    }

    /// <summary>Tiles within <see cref="BesideRoof"/> of a roof's edge.</summary>
    private static HashSet<Vector2i> Beside(HashSet<Vector2i> roofed)
    {
        var beside = new HashSet<Vector2i>();
        foreach (var tile in roofed)
        {
            if (Steps.All(step => roofed.Contains(tile + step)))
                continue;

            for (var x = -BesideRoof; x <= BesideRoof; x++)
            for (var y = -BesideRoof; y <= BesideRoof; y++)
                beside.Add(tile + new Vector2i(x, y));
        }

        return beside;
    }

    /// <summary>A random tile of the best rank, clear floor before cluttered at the same rank.</summary>
    private Vector2i PickRanked(FreeTileScan scan, bool roomy)
    {
        var best = int.MaxValue;
        var candidates = new List<Vector2i>();
        foreach (var tile in scan.Walkable)
        {
            var score = scan.Rank.GetValueOrDefault(tile) * 2 + (scan.Clear.Contains(tile) ? 0 : 1);
            if (score > best)
                continue;

            if (score < best)
            {
                best = score;
                candidates.Clear();
            }

            candidates.Add(tile);
        }

        return _random.Pick(roomy ? Roomiest(candidates, scan.Clear) : candidates);
    }

    /// <summary>
    /// The tiles with at least three clear ones round them, so two more dens beside one don't shut it in; with none, those
    /// with the most.
    /// </summary>
    public static List<Vector2i> Roomiest(List<Vector2i> tiles, IReadOnlySet<Vector2i> clear)
    {
        const int enough = 3;
        var room = new Dictionary<Vector2i, int>();
        foreach (var tile in tiles)
        {
            var beside = 0;
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
            {
                if ((x != 0 || y != 0) && clear.Contains(tile + new Vector2i(x, y)))
                    beside++;
            }

            room[tile] = Math.Min(beside, enough);
        }

        var most = room.Values.DefaultIfEmpty().Max();
        return tiles.Where(tile => room[tile] == most).ToList();
    }

    /// <summary>A random tile <see cref="NativeMin"/>-<see cref="NativeMax"/> tiles from a point, else the nearest band that has one.</summary>
    private Vector2i PickNear(List<Vector2i> pool, Vector2i focus)
    {
        foreach (var (min, max) in new[] { (NativeMin, NativeMax), (0, NativeMax), (0, NativeMax * 2) })
        {
            var band = pool.Where(tile => (tile - focus).Length >= min && (tile - focus).Length <= max).ToList();
            if (band.Count > 0)
                return _random.Pick(band);
        }

        return _random.Pick(pool);
    }

    /// <summary>
    /// The reachable roofed tile nearest the middle of a site's roofed floor (else of the floor beside its buildings),
    /// where natives gather before its objective is placed; null if it has neither.
    /// </summary>
    private Vector2i? SiteFocus(Entity<MapGridComponent> grid, Box2i bounds)
    {
        var scan = ScanTiles(grid, bounds);
        foreach (var rank in new[] { 0, 1 })
        {
            var tiles = scan.Walkable.Where(tile => scan.Rank.GetValueOrDefault(tile, 2) == rank).ToList();
            if (tiles.Count == 0)
                continue;

            // The average can fall between two buildings; the tile itself stands on their floor.
            var middle = new System.Numerics.Vector2((float) tiles.Average(t => t.X), (float) tiles.Average(t => t.Y));
            return tiles.MinBy(tile => (new System.Numerics.Vector2(tile.X, tile.Y) - middle).LengthSquared());
        }

        return null;
    }

    private bool HasDoor(Entity<MapGridComponent> grid, Vector2i index)
    {
        var anchored = _map.GetAnchoredEntities(grid, grid.Comp, index);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<Content.Shared.Doors.Components.DoorComponent>(uid))
                return true;
        }

        return false;
    }

    private static readonly Vector2i[] Steps = { Vector2i.Up, Vector2i.Down, Vector2i.Left, Vector2i.Right };

    /// <summary>Walkable floor reachable through doors: a planet site's pockets open to its edge, or a wreck's largest deck.</summary>
    private List<Vector2i> Reachable(HashSet<Vector2i> walkable, HashSet<Vector2i> doors, Box2i? bounds)
    {
        var seen = new HashSet<Vector2i>();
        var best = new List<Vector2i>();
        var open = new List<Vector2i>();
        var queue = new Queue<Vector2i>();
        foreach (var start in walkable)
        {
            if (!seen.Add(start))
                continue;

            var region = new List<Vector2i>();
            var edge = false;
            queue.Enqueue(start);
            while (queue.TryDequeue(out var at))
            {
                if (walkable.Contains(at))
                    region.Add(at);
                if (bounds is { } box && (at.X == box.Left || at.Y == box.Bottom || at.X == box.Right - 1 || at.Y == box.Top - 1))
                    edge = true;

                foreach (var step in Steps)
                {
                    var next = at + step;
                    if ((walkable.Contains(next) || doors.Contains(next)) && seen.Add(next))
                        queue.Enqueue(next);
                }
            }

            if (edge)
                open.AddRange(region);
            if (region.Count > best.Count)
                best = region;
        }

        // A planet site with no floor open to its edge has nowhere reachable; a sealed interior is no fallback.
        return bounds != null ? open : best;
    }

    /// <summary>Every tile of a wreck, or the ground tiles within a planet site's bounds.</summary>
    private IEnumerable<TileRef> SiteTiles(Entity<MapGridComponent> grid, Box2i? bounds)
    {
        if (bounds is not { } box)
        {
            foreach (var tile in _map.GetAllTiles(grid, grid.Comp))
                yield return tile;
            yield break;
        }

        for (var x = box.Left; x < box.Right; x++)
        {
            for (var y = box.Bottom; y < box.Top; y++)
            {
                var tile = _map.GetTileRef(grid, grid.Comp, new Vector2i(x, y));
                if (!tile.Tile.IsEmpty)
                    yield return tile;
            }
        }
    }
}
