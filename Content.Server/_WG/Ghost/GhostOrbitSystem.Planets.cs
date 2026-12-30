using System.Linq;
using System.Numerics;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.Planets;
using Content.Shared.Database;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Ghost;

// The planets of the Places tab: who is at each of their layers, and the way to one.
public sealed partial class GhostOrbitSystem
{
    [Dependency] private SharedMapSystem _map = default!;

    /// <summary>The marker in the middle of a planet's orbit. The planet's own entry has the way there.</summary>
    private static readonly EntProtoId OrbitMarker = "WGOrbitBeacon";

    /// <summary>How far round its body a planet's space goes while its own map isn't there to say.</summary>
    private const float SpaceRange = 2000f;

    /// <summary>
    /// Fills in how many listed people are at each layer of every listed planet: in space within the range a ship can enter
    /// its orbit from, at the nearest planet if there are two, and by map for the rest. It goes by the positions in the list, so
    /// it tells nobody more than that does.
    /// </summary>
    private void CountPlanets(List<GhostOrbitTarget> targets, bool isAdmin)
    {
        var planets = new List<(int Index, MapId Map, Vector2 Position, float Range, bool Surface)>();
        var layers = new Dictionary<MapId, (int Planet, GhostPlanetLayer Layer)>();
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.Category != GhostOrbitCategory.Place || !TryGetEntity(target.Entity, out var uid) || !TryComp<WGSectorPlanetComponent>(uid, out var body))
                continue;

            var range = TryGetEntity(body.OrbitMap, out var orbit) && TryComp<WGOrbitLayerComponent>(orbit, out var layer) ? layer.Range : SpaceRange;
            var network = isAdmin ? NetworkOf(body) : null;
            if (network != null)
            {
                foreach (var map in network.Layers.Concat(network.LowerLayers))
                {
                    if (TryComp<MapComponent>(map, out var comp))
                        layers[comp.MapId] = (planets.Count, map == network.OrbitMap ? GhostPlanetLayer.Orbit : GhostPlanetLayer.Planetside);
                }
            }

            planets.Add((i, target.Map, target.Position, range, network != null));
        }

        if (planets.Count == 0)
            return;

        var people = new GhostPlanetPeople[planets.Count];
        foreach (var target in targets)
        {
            if (target.Category is not (GhostOrbitCategory.Alive or GhostOrbitCategory.Critical or GhostOrbitCategory.Xenonid
                or GhostOrbitCategory.Disconnected or GhostOrbitCategory.Dead))
                continue;

            if (layers.TryGetValue(target.Map, out var at))
            {
                if (at.Layer == GhostPlanetLayer.Orbit)
                    people[at.Planet].Orbit++;
                else
                    people[at.Planet].Planetside++;
                continue;
            }

            var nearest = -1;
            var least = float.MaxValue;
            for (var i = 0; i < planets.Count; i++)
            {
                if (planets[i].Map != target.Map)
                    continue;

                var distance = Vector2.Distance(planets[i].Position, target.Position);
                if (distance <= planets[i].Range && distance < least)
                    (nearest, least) = (i, distance);
            }

            if (nearest >= 0)
                people[nearest].Space++;
        }

        for (var i = 0; i < planets.Count; i++)
        {
            var target = targets[planets[i].Index];
            people[i].Surface = planets[i].Surface;
            target.Planet = people[i];
            targets[planets[i].Index] = target;
        }
    }

    /// <summary>A planet's own maps, or null while they aren't there.</summary>
    private WGPlanetNetworkComponent? NetworkOf(WGSectorPlanetComponent body)
    {
        return TryGetEntity(body.Network, out var uid) && TryComp<WGPlanetNetworkComponent>(uid, out var network)
            && Exists(network.OrbitMap) && Exists(network.GroundMap)
            ? network
            : null;
    }

    private void OnLayer(GhostOrbitLayerEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { Valid: true } ghost || !_ghostQuery.HasComp(ghost)
            || !TryGetEntity(msg.Planet, out var planet) || !TryComp<WGSectorPlanetComponent>(planet, out var body))
            return;

        if (msg.Layer == GhostPlanetLayer.Space)
        {
            OnWarp(new GhostOrbitWarpEvent(msg.Planet), args);
            return;
        }

        if (!_admin.IsAdmin(ghost))
        {
            _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ghost):player} tried to go to the admin-only {msg.Layer.ToString()} layer of {ToPrettyString(planet.Value)}");
            return;
        }

        if (NetworkOf(body) is not { } network)
            return;

        _adminLog.Add(LogType.GhostWarp, $"{ToPrettyString(ghost)} ghost warped to the {msg.Layer.ToString()} layer of {ToPrettyString(planet.Value)}");
        var coordinates = msg.Layer == GhostPlanetLayer.Orbit ? new EntityCoordinates(network.OrbitMap, network.Centre) : GroundOf(network);
        Teleport(ghost, coordinates, msg.Planet, args.SenderSession);
    }

    /// <summary>
    /// The ground under the middle of a planet's orbit. Terrain is only made around people, and a ghost alone sees none, so
    /// where there is none yet it is the site nearest to there.
    /// </summary>
    private EntityCoordinates GroundOf(WGPlanetNetworkComponent network)
    {
        var centre = new Vector2i((int) MathF.Floor(network.Centre.X), (int) MathF.Floor(network.Centre.Y));
        var spot = new EntityCoordinates(network.GroundMap, network.Centre);
        if (TryComp<MapGridComponent>(network.GroundMap, out var grid) && !_map.GetTileRef(network.GroundMap, grid, centre).Tile.IsEmpty)
            return spot;

        var least = float.MaxValue;
        var sites = AllEntityQuery<WGPoiSignalComponent>();
        while (sites.MoveNext(out var site))
        {
            if (site.Ground != network.GroundMap)
                continue;

            var at = new Vector2(site.Origin.X + 0.5f, site.Origin.Y + 0.5f);
            var distance = Vector2.Distance(at, network.Centre);
            if (distance >= least)
                continue;

            least = distance;
            spot = new EntityCoordinates(network.GroundMap, at);
        }

        return spot;
    }
}
