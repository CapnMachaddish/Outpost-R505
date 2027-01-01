using System.Linq;
using System.Numerics;
using Content.Server._WG.Planets;
using Content.Shared._FarHorizons.StarSystem;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Lattice;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._WG.Contracts;

/// <summary>Offer areas and the board's map data.</summary>
public sealed partial class WGContractSystem
{
    /// <summary>Smallest radius of an offer's area, in metres.</summary>
    public const float AreaMinRadius = 600f;

    /// <summary>Largest radius of an offer's area, in metres.</summary>
    public const float AreaMaxRadius = 3000f;

    /// <summary>An area's radius as a share of the width of the band round its contractor its site may be in.</summary>
    private const float AreaShare = 0.35f;

    /// <summary>Tries at a clear point inside an area before the site is looked for in the whole band instead.</summary>
    private const int AreaAttempts = 40;

    /// <summary>How far a sweep or deploy point keeps from grids and stations.</summary>
    private const float PointClearance = 1000f;

    /// <summary>How long the map's bands, worlds and stations are kept before they are read again.</summary>
    private static readonly TimeSpan MapContextLifetime = TimeSpan.FromSeconds(30);

    private WGContractMapContext? _mapContext;
    private TimeSpan _mapContextAt;

    /// <summary>The board's station the kept map was read round; another station's board reads its own.</summary>
    private EntityUid? _mapContextBoard;

    /// <summary>The kept map's contractor stations, each with where it is and who calls it home, in order.</summary>
    private readonly List<(EntityUid Station, Vector2 At, List<WGContractorPrototype> Contractors)> _mapPins = new();

    /// <summary>The station each of the kept map's field anchors stands on, by index, and whether its grid hides from radar.</summary>
    private readonly List<(EntityUid? Station, bool Secret)> _mapAnchorStations = new();

    /// <summary>The kept map as each company's members see it, by company ("" for none); dropped when the map is read again.</summary>
    private readonly Dictionary<string, WGContractMapContext> _mapContextsFor = new();

    /// <summary>The kept map <see cref="_mapContextsFor"/> was filtered from.</summary>
    private WGContractMapContext? _mapContextsOf;

    /// <summary>How far a field anchor may lie from the anchor entity it was copied from and still be matched to it, in metres.</summary>
    private const float AnchorMatchRange = 16f;

    /// <summary>Where a space site may go: its band, its clearances, how many points it spaces and whether it keeps apart from other work.</summary>
    private readonly record struct SiteBand(float Min, float Max, float Clearance, int Points = 1, float Lattice = 0f, bool Spaced = true);

    /// <summary>The band round its contractor an objective's site is picked in; null for station or world work.</summary>
    private SiteBand? SpaceBand(WGContract contract, WGContractObjective objective)
    {
        if (objective.Planet != null)
            return null;

        return objective switch
        {
            WGContractBounty o => new SiteBand(o.MinDistance, o.MaxDistance, o.StationClearance, Lattice: o.LatticeClearance),
            WGContractRecovery o => new SiteBand(o.MinDistance, o.MaxDistance, o.StationClearance),
            WGContractTow o => new SiteBand(o.MinDistance, o.MaxDistance, o.StationClearance),
            WGContractSurvey o => new SiteBand(o.MinDistance, o.MaxDistance, o.StationClearance),
            // A rendezvous is beside its station, where patrols and traffic already are.
            WGContractEscort o => new SiteBand(o.MinDistance, o.MaxDistance, EscortClearance, Spaced: false),
            WGContractClear o => new SiteBand(o.MinDistance, o.MaxDistance, o.StationClearance),
            WGContractRepair o => new SiteBand(o.MinDistance, o.MaxDistance, o.StationClearance),
            WGContractDownload o => new SiteBand(o.MinDistance, o.MaxDistance, o.StationClearance),
            WGContractInspect o => new SiteBand(o.MinDistance, o.MaxDistance, o.StationClearance),
            WGContractOperation o => new SiteBand(o.MinDistance, o.MaxDistance, o.StationClearance),
            WGContractPicket o => new SiteBand(o.MinDistance, o.MaxDistance, o.StationClearance, Lattice: o.LatticeClearance),
            WGContractSweep o => new SiteBand(o.MinDistance, o.MaxDistance, PointClearance, Math.Max(1, contract.Count), Spaced: false),
            WGContractDeploy o => new SiteBand(o.MinDistance, o.MaxDistance, PointClearance, Math.Max(1, contract.Count), Spaced: false),
            _ => null,
        };
    }

    /// <summary>An area's radius for a band, wide enough for every point a sweep or deploy spaces apart in it.</summary>
    public static float AreaRadius(float min, float max, int points)
    {
        var radius = Math.Clamp((Math.Max(min, max) - min) * AreaShare, AreaMinRadius, AreaMaxRadius);
        return points > 1 ? Math.Max(radius, SweepSpacing * MathF.Sqrt(points) * 1.2f) : radius;
    }

    /// <summary>Rolls an offer's site circle. True when there's no space site; false when no clear circle is found.</summary>
    private bool RollArea(WGContract contract, WGContractPrototype template)
    {
        if (SpaceBand(contract, Objective(contract)) is not { } band)
            return true;

        var radius = AreaRadius(band.Min, band.Max, band.Points);
        var far = Math.Max(band.Min, band.Max);
        // The circle's middle stays far enough in that most of it lies in the band; a narrow band's sits on its middle.
        var inner = band.Min + radius * 0.5f;
        var outer = far - radius * 0.5f;
        if (outer < inner)
            inner = outer = (band.Min + far) / 2f;

        // Half the radius past the Lattice clearance, as at the band's edges: most of the circle is usable.
        var lattice = band.Lattice > 0f ? band.Lattice + radius * 0.5f : 0f;
        if (PickSite(contract.Home, inner, outer, band.Clearance, lattice, band.Spaced, quiet: true, apart: contract) is not { } centre)
            return false;

        contract.Area = centre;
        contract.AreaRadius = radius;
        return true;
    }

    /// <summary>A clear point in the posted area, falling back to the contractor's band.</summary>
    private MapCoordinates? PickSite(WGContract contract, float min, float max, float clearance, bool quiet = false)
    {
        var band = SpaceBand(contract, Objective(contract));
        var lattice = band?.Lattice ?? 0f;
        var spaced = band?.Spaced ?? true;
        if (contract.Area is { } area)
        {
            GatherSiteObstacles();
            for (var attempt = 0; attempt < AreaAttempts; attempt++)
            {
                var point = area.Position + _random.NextAngle().ToVec() * contract.AreaRadius * MathF.Sqrt(_random.NextFloat());
                // Room apart from other work is asked for while there are tries to spare, then given up.
                if (ClearSite(area.MapId, point, clearance, lattice, spaced && attempt < AreaAttempts * 3 / 4, contract))
                    return new MapCoordinates(point, area.MapId);
            }

            Log.Debug($"Contract {contract.Id}'s posted area has filled up; looking in its whole band.");
        }

        return PickSite(contract.Home, min, max, clearance, lattice, spaced, quiet, contract);
    }

    /// <summary>How far a site keeps from another contract's site and from encounter ships, while there is room to.</summary>
    public const float SiteSpacing = 3000f;

    /// <summary>How far apart the middles of posted offers' areas are kept, while there is room to.</summary>
    public const float AreaSpacing = 2000f;

    /// <summary>Whether a site may go at a point, after <see cref="GatherSiteObstacles"/>: open space, past the Lattice's ring by a margin, and if spaced, apart from other work.</summary>
    private bool ClearSite(MapId map, Vector2 point, float clearance, float lattice = 0f, bool spaced = false, WGContract? apart = null)
    {
        // The ring test is cheapest and rules out most of a band near the middle, so it goes first.
        return (lattice <= 0f || !_lattice.NearRing(map, point, lattice))
               && _scheduler.IsClearSpace(map, point, SiteClearance, clearance)
               && !_lattice.NearAnchor(map, point, AnchorClearance)
               && !PlayerNearSite(map, point)
               && (!spaced || !NearOtherWork(map, point, apart));
    }

    /// <summary>
    /// What a site search keeps clear of, gathered once a search: a crowded sector tries hundreds of points for one offer.
    /// Never kept for the next search, since the site this one finds is in its way.
    /// </summary>
    private readonly List<MapCoordinates> _sitePlayers = new();
    private readonly List<(WGContract Contract, MapCoordinates At, float Range)> _siteWork = new();
    private readonly List<(EntityUid Encounter, MapCoordinates At)> _siteShips = new();

    private void GatherSiteObstacles()
    {
        _sitePlayers.Clear();
        _siteWork.Clear();
        _siteShips.Clear();

        var players = EntityQueryEnumerator<Robust.Shared.Player.ActorComponent, TransformComponent>();
        while (players.MoveNext(out var player, out _, out var xform))
        {
            if (!HasComp<Content.Shared.Ghost.GhostComponent>(player))
                _sitePlayers.Add(new MapCoordinates(_transform.GetWorldPosition(xform), xform.MapID));
        }

        foreach (var contract in _contracts.Values)
        {
            if (contract.Status == WGContractStatus.Active)
            {
                if (contract.Site is { } site)
                    _siteWork.Add((contract, site, SiteSpacing));
                foreach (var spot in contract.Points)
                {
                    _siteWork.Add((contract, spot, SiteSpacing));
                }
            }
            else if (contract.Status == WGContractStatus.Offered && contract.Area is { } area)
            {
                _siteWork.Add((contract, area, AreaSpacing));
            }
        }

        var encounters = EntityQueryEnumerator<Content.Server._WG.Encounters.Components.WGEncounterComponent>();
        while (encounters.MoveNext(out var uid, out var encounter))
        {
            // Freight and round-long patrols are traffic.
            if (encounter.Resolution != null || encounter.Freight || encounter.Lifetime == Content.Shared._WG.Encounters.WGEncounterLifetime.Persistent)
                continue;

            foreach (var ship in encounter.Ships.Values)
            {
                if (TryComp(ship.Grid, out TransformComponent? xform))
                    _siteShips.Add((uid, new MapCoordinates(_transform.GetWorldPosition(xform), xform.MapID)));
            }
        }
    }

    /// <summary>Whether a player who is no ghost is within the clearance a site keeps from them.</summary>
    private bool PlayerNearSite(MapId map, Vector2 point)
    {
        foreach (var player in _sitePlayers)
        {
            if (player.MapId == map && Vector2.DistanceSquared(player.Position, point) <= PlayerClearance * PlayerClearance)
                return true;
        }

        return false;
    }

    /// <summary>Whether a point is close to another contract's site or points, another offer's posted area, or an encounter's ships.</summary>
    private bool NearOtherWork(MapId map, Vector2 point, WGContract? apart)
    {
        foreach (var (contract, at, range) in _siteWork)
        {
            if (contract != apart && Within(at, map, point, range))
                return true;
        }

        foreach (var (encounter, at) in _siteShips)
        {
            // The contract's own target is where the site is.
            if (apart != null && (apart.EncounterEntity == encounter || apart.TwistEncounter == encounter))
                continue;

            if (Within(at, map, point, SiteSpacing))
                return true;
        }

        return false;
    }

    private static bool Within(MapCoordinates at, MapId map, Vector2 point, float range)
    {
        return at.MapId == map && Vector2.DistanceSquared(at.Position, point) < range * range;
    }

    /// <summary>Where a contract's work lies, as the board's map draws it; null for work with no place to show.</summary>
    private WGContractMapView? MapView(WGContract contract, WGContractPrototype proto)
    {
        // The introduction reveals the hidden port only once someone takes the delivery.
        if (proto.ID == Introduction && contract.Status == WGContractStatus.Offered)
            return null;

        var map = new WGContractMapView();
        if (contract.Area is { } area)
        {
            map.Centre = area.Position;
            map.Radius = contract.AreaRadius;
            map.Band = BandName(area);
        }

        switch (Objective(contract))
        {
            case WGContractCourier:
                AddStop(map, contract.Origin ?? contract.Pickup ?? PostedAt(contract, proto));
                AddStop(map, contract.Destination);
                break;
            case WGContractSupply { Planet: null }:
                AddStop(map, PostedAt(contract, proto));
                AddStop(map, contract.Destination);
                break;
            case WGContractMailRun:
                AddStop(map, PostedAt(contract, proto));
                foreach (var stop in contract.Stops)
                {
                    AddStop(map, stop);
                }

                break;
            case WGContractEscort:
                AddStop(map, contract.Home);
                AddStop(map, contract.Destination);
                break;
            case WGContractErrand:
                AddStop(map, contract.Home);
                break;
            // Without a marker the chart, which a board opens on, would leave these out.
            case WGContractFence:
            case WGContractResponse:
            case WGContractPests:
                AddStop(map, PostedAt(contract, proto));
                break;
            case WGContractLaunch:
                AddStop(map, PostedAt(contract, proto));
                break;
        }

        // An outpost's supplies are drawn at the world it was built on, not at the board's station.
        if ((contract.TurnInGround ?? contract.PlanetGround) is { } ground && !TerminatingOrDeleted(ground) && WorldCentre(ground) is { } world)
        {
            if (contract.TurnInGround != null)
                map.Route.Clear();

            map.Centre = world;
            map.Radius = 0f;
            map.World = Name(ground);
            map.Cavern = Objective(contract).Planet is { Cavern: true };
        }

        // A run or a world's work lies in the band of where it ends.
        if (map.Band == null && SectorMap() is { } sector && (map.Centre ?? (map.Route.Count > 0 ? map.Route[^1] : null)) is { } end)
            map.Band = BandName(new MapCoordinates(end, sector));

        return map.Centre != null || map.Route.Count > 0 ? map : null;
    }

    /// <summary>The map the public board's station is on: the sector.</summary>
    private MapId? SectorMap()
    {
        return BoardStation() is { } board && _station.GetLargestGrid(board) is { } grid ? Transform(grid).MapID : null;
    }

    /// <summary>The station an offer's cargo waits at before it is taken: the public board's, else its contractor's own.</summary>
    private EntityUid? PostedAt(WGContract contract, WGContractPrototype proto)
    {
        return _proto.Index(proto.Contractor).Board == WGContractBoards.Central ? BoardStation() : contract.Home;
    }

    private void AddStop(WGContractMapView map, EntityUid? station)
    {
        if (station is { } uid && !TerminatingOrDeleted(uid) && StationCentre(uid) is { } at)
            map.Route.Add(at);
    }

    /// <summary>Where a world lies on the sector map, from the network its ground belongs to.</summary>
    private Vector2? WorldCentre(EntityUid ground)
    {
        var networks = EntityQueryEnumerator<WGPlanetNetworkComponent>();
        while (networks.MoveNext(out var network))
        {
            if (network.GroundMap == ground)
                return network.Centre;
        }

        return null;
    }

    /// <summary>The surface built for the world whose centre lies nearest a point, within a kilometre.</summary>
    private string? SurfaceAt(Vector2 position)
    {
        string? best = null;
        var nearest = 1000f;
        var networks = EntityQueryEnumerator<WGPlanetNetworkComponent>();
        while (networks.MoveNext(out var network))
        {
            var distance = (network.Centre - position).Length();
            if (distance >= nearest)
                continue;

            nearest = distance;
            best = network.Surface;
        }

        return best;
    }

    /// <summary>The name of the Lattice band a point lies in, or null off the Lattice.</summary>
    private string? BandName(MapCoordinates point)
    {
        return _lattice.BandOf(point, out _) is { } band ? Loc.GetString(band.Name) : null;
    }

    /// <summary>
    /// The map as one viewer may see it: only stations a contractor open to them calls home, and no well of a base that
    /// hides from radar unless its pin is shown, so a members-only or unlisted base gives away neither.
    /// </summary>
    private WGContractMapContext MapContextFor(Dictionary<string, EntityUid> homes, string? company)
    {
        var shared = MapContext(homes);
        if (_mapContextsOf != shared)
        {
            _mapContextsFor.Clear();
            _mapContextsOf = shared;
        }

        var key = company ?? string.Empty;
        if (_mapContextsFor.TryGetValue(key, out var kept))
            return kept;

        var context = new WGContractMapContext
        {
            Bands = shared.Bands,
            Worlds = shared.Worlds,
            Anchors = shared.Anchors,
            AnchorsStanding = shared.AnchorsStanding,
            AnchorPoints = shared.AnchorPoints,
            AnchorAlive = shared.AnchorAlive,
            Thresholds = shared.Thresholds,
            Reach = shared.Reach,
            Sector = shared.Sector,
        };

        var shown = new HashSet<EntityUid>();
        var board = _mapContextBoard;
        foreach (var (station, at, contractors) in _mapPins)
        {
            var open = contractors.FirstOrDefault(c => c.Companies.Count == 0 || company != null && c.Companies.Any(m => m.Id == company));
            if (open == null)
                continue;

            shown.Add(station);
            context.Stations.Add(new WGContractMapStation(StationName(station), open.Color, at, station == board));
        }

        // Primary anchors, rests, relays and open stations hold the bands everyone sees; a hidden base's well shows with its pin.
        for (var i = 0; i < shared.FieldAnchors.Count && i < shared.FieldStrengths.Count; i++)
        {
            if (i < _mapAnchorStations.Count && _mapAnchorStations[i] is { Secret: true } secret
                && (secret.Station is not { } owner || !shown.Contains(owner)))
                continue;

            context.FieldAnchors.Add(shared.FieldAnchors[i]);
            context.FieldStrengths.Add(shared.FieldStrengths[i]);
        }

        _mapContextsFor[key] = context;
        return context;
    }

    /// <summary>The bands, worlds and contractor stations the map draws behind the offers, read again now and then.</summary>
    private WGContractMapContext MapContext(Dictionary<string, EntityUid> homes)
    {
        var now = _timing.CurTime;
        var boardStation = BoardStation();
        if (_mapContext != null && boardStation == _mapContextBoard && now >= _mapContextAt && now - _mapContextAt < MapContextLifetime)
            return _mapContext;

        var context = new WGContractMapContext();
        _mapPins.Clear();
        _mapAnchorStations.Clear();
        // A station entity sits in nullspace; the sector is the map its largest grid is on.
        if (boardStation is { } board && _station.GetLargestGrid(board) is { } grid && Transform(grid).MapUid is { } sector)
        {
            context.Sector = GetNetEntity(sector);
            if (TryComp<WGLatticeFieldComponent>(sector, out var field) && _proto.TryIndex(field.Profile, out var profile))
            {
                context.Anchors = field.HexAlive.Count;
                context.AnchorsStanding = field.HexAlive.Count(alive => alive);
                context.AnchorPoints.AddRange(field.Hex);
                context.AnchorAlive.AddRange(field.HexAlive);
                for (var i = 0; i < profile.Bands.Count; i++)
                {
                    var inner = i < field.Edges.Count ? field.Edges[i] : profile.Bands[i].Edge;
                    context.Bands.Add(new WGContractMapBand(Loc.GetString(profile.Bands[i].Name), inner) { Garbled = profile.Bands[i].Garbled });
                }

                context.Reach = profile.Reach;
                context.Thresholds.AddRange(field.Thresholds);
                for (var i = 0; i < field.Anchors.Count && i < field.Strengths.Count; i++)
                {
                    context.FieldAnchors.Add(field.Anchors[i]);
                    context.FieldStrengths.Add(field.Strengths[i]);
                    _mapAnchorStations.Add(field.Strengths[i] < 0f ? AnchorStation(sector, field.Anchors[i]) : (null, false));
                }
            }

            if (TryComp<StarSystemMapComponent>(sector, out var system) && system.StarSystem is { } planets)
            {
                foreach (var planet in planets.Planets)
                {
                    // A world's hazard pay and quarantine come from the ground built for it, which sits at its centre.
                    var surface = SurfaceAt(planet.Position);
                    var hazard = surface != null && FaunaFor(surface) is { } fauna ? fauna.HazardPay : 1f;
                    var quarantined = surface != null && ExcludedWorlds.Contains(surface);
                    context.Worlds.Add(new WGContractMapWorld(planet.Name, planet.Position, planet.Radius, hazard, quarantined));
                }
            }
        }

        foreach (var group in homes.Where(h => h.Key != Fixer).GroupBy(h => h.Value))
        {
            var contractors = group.Select(h => _proto.Index<WGContractorPrototype>(h.Key)).OrderBy(c => c.Order).ToList();
            if (StationCentre(group.Key) is { } at)
            {
                _mapPins.Add((group.Key, at, contractors));
                context.Stations.Add(new WGContractMapStation(StationName(group.Key), contractors[0].Color, at, group.Key == boardStation));
            }
        }

        _mapContext = context;
        _mapContextAt = now;
        _mapContextBoard = boardStation;
        return context;
    }

    /// <summary>
    /// The station the Lattice anchor nearest a field anchor's point stands on, if one lies close enough, and whether its
    /// grid hides its label from radar. The field's copy is only refreshed now and then, so it may sit a little off.
    /// </summary>
    private (EntityUid? Station, bool Secret) AnchorStation(EntityUid sector, Vector2 position)
    {
        EntityUid? nearest = null;
        var best = AnchorMatchRange * AnchorMatchRange;
        var anchors = EntityQueryEnumerator<WGLatticeAnchorComponent, TransformComponent>();
        while (anchors.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid != sector)
                continue;

            var distance = Vector2.DistanceSquared(_transform.GetWorldPosition(xform), position);
            if (distance >= best)
                continue;

            best = distance;
            nearest = uid;
        }

        if (nearest is not { } anchor)
            return (null, false);

        var secret = Transform(anchor).GridUid is { } grid && TryComp<IFFComponent>(grid, out var iff)
                     && (iff.Flags & (IFFFlags.Hide | IFFFlags.HideLabel | IFFFlags.HideLabelAlways)) != 0;
        return (_station.GetOwningStation(anchor), secret);
    }
}
