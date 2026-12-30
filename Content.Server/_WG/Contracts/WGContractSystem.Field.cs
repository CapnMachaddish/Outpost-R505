using System.Linq;
using Content.Server._WG.PlanetCargoHubs;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Planets;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Contracts;

/// <summary>Planetside work without flying back to space: boards on a world, and turn-ins at its cargo hubs and outposts.</summary>
public sealed partial class WGContractSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;

    /// <summary>Tiles past a cargo hub's site that still count as at the hub.</summary>
    private const int HubMargin = 4;

    /// <summary>The widest any outpost pad reaches, for the lookup round a delivery.</summary>
    private const float MaxPadRange = 8f;

    /// <summary>The ground of the world an entity is on, from any of its layers; null off a planet.</summary>
    private EntityUid? WorldGround(EntityUid uid)
    {
        if (Transform(uid).MapUid is not { } map || !TryComp<WGPlanetLayerComponent>(map, out var layer)
            || !TryGetEntity(layer.Network, out var network) || !TryComp<WGPlanetNetworkComponent>(network, out var net))
            return null;

        return net.GroundMap;
    }

    /// <summary>Whether a board lists an offer and hands out its cargo: its contractor's own board, or a planetside board on its world.</summary>
    private bool BoardPosts(EntityUid board, WGContract contract)
    {
        var tag = CompOrNull<WGContractBoardComponent>(board)?.Board ?? WGContractBoards.Central;
        if (tag != WGContractBoards.Planetside)
            return _proto.Index(_proto.Index(contract.Prototype).Contractor).Board == tag;

        return FieldWorld(contract) is { } ground && WorldGround(board) == ground;
    }

    /// <summary>
    /// Whether an offer taken at a planetside board can start on that board's world, which a station board's offer
    /// would leave for another one.
    /// </summary>
    private bool FieldSiteOpen(EntityUid board, WGContract contract)
    {
        if (CompOrNull<WGContractBoardComponent>(board)?.Board != WGContractBoards.Planetside
            || Objective(contract) is not { Planet: { } planet } objective || objective is WGContractSweep or WGContractSupply
            || contract.PlanetGround is not { } ground || HeldSite(contract) != null)
            return true;

        if (planet.Cavern)
            return HasCavern(ground);

        return TryComp<WGPlanetPoiComponent>(ground, out var record) && FreeSite(record) != null;
    }

    /// <summary>The world a contract's work is on: a planetside site's, or an outpost supply's; null for work in space.</summary>
    private EntityUid? FieldWorld(WGContract contract)
    {
        return Objective(contract).Planet != null ? contract.PlanetGround : contract.TurnInGround;
    }

    /// <summary>The planetside board on a world nearest a mob, for a planetside offer taken there.</summary>
    private EntityUid? FieldBoard(EntityUid mob, EntityUid ground)
    {
        var from = _transform.GetWorldPosition(mob);
        EntityUid? best = null;
        var bestDistance = float.MaxValue;
        var boards = EntityQueryEnumerator<WGContractBoardComponent, TransformComponent>();
        while (boards.MoveNext(out var uid, out var comp, out var xform))
        {
            if (comp.Board != WGContractBoards.Planetside || xform.GridUid == null || WorldGround(uid) != ground)
                continue;

            var distance = (_transform.GetWorldPosition(xform) - from).Length();
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = uid;
            }
        }

        return best;
    }

    /// <summary>The world whose hubs and outpost pads take a contract's delivery: a chain's outpost, or a planetside recovery's or supply's site.</summary>
    private EntityUid? TurnInWorld(WGContract contract)
    {
        if (contract.TurnInGround is { } outpost)
            return outpost;

        return Objective(contract) is WGContractRecovery { Planet: not null } or WGContractSupply { Planet: not null }
            ? contract.PlanetGround
            : null;
    }

    /// <summary>
    /// Whether a delivery is where it may be handed in: on its destination station, or for planetside work at a cargo hub
    /// or a built outpost on the site's world. An outpost chain's supply is handed in on its world alone.
    /// </summary>
    private bool AtTurnIn(EntityUid item, WGContract contract)
    {
        var outpost = Objective(contract) is WGContractSupply { Outpost: true } && contract.TurnInGround != null;
        if (contract.DeadDrop is { } chute && AtDeadDrop(item, chute))
            return true;
        if (!outpost && OnStation(item, contract.Destination))
            return true;

        if (TurnInWorld(contract) is not { } ground || TerminatingOrDeleted(ground) || Transform(item).MapUid != ground)
            return false;

        var at = _transform.GetMapCoordinates(item);
        return AtHub(ground, at) || AtPad(at);
    }

    /// <summary>Whether a point on a world's ground is on one of its cargo hubs.</summary>
    private bool AtHub(EntityUid ground, MapCoordinates at)
    {
        if (!TryComp<WGPlanetCargoHubsComponent>(ground, out var hubs) || !TryComp<WGPlanetPoiComponent>(ground, out var record)
            || !TryComp<MapGridComponent>(ground, out var grid))
            return false;

        var tile = _map.WorldToTile(ground, grid, at.Position);
        foreach (var station in hubs.Stations)
        {
            if (!TryComp<WGPlanetCargoHubComponent>(station, out var hub)
                || record.Sites.FirstOrDefault(s => s.Origin == hub.Origin) is not { } site)
                continue;

            var reach = new Box2i(site.Bounds.BottomLeft - new Vector2i(HubMargin, HubMargin), site.Bounds.TopRight + new Vector2i(HubMargin, HubMargin));
            if (reach.Contains(tile))
                return true;
        }

        return false;
    }

    /// <summary>Whether a point is beside a built outpost's pad.</summary>
    private bool AtPad(MapCoordinates at)
    {
        foreach (var pad in _lookup.GetEntitiesInRange<WGContractTurnInPadComponent>(at, MaxPadRange))
        {
            if ((_transform.GetWorldPosition(pad) - at.Position).Length() <= pad.Comp.Range)
                return true;
        }

        return false;
    }
}
