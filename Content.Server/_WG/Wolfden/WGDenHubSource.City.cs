using System.Linq;
using System.Numerics;
using Content.Server._WG.PlanetCities;
using Content.Server._WG.PlanetCities.Plots;
using Content.Server.Decals;
using Content.Shared.EntityTable;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfden;

/// <summary>A hub that is a city: its buildings, its lamps and who lives there.</summary>
public sealed partial class WGDenHubSource
{
    /// <summary>How many of the buildings nobody lives in are dark.</summary>
    private const float Dark = 0.85f;

    /// <summary>How many buildings have somebody in them where only a few people live.</summary>
    private const float FewAtHome = 0.25f;

    private IEnumerable<EntityUid> BuildCity(IEntityManager entMan, Entity<MapGridComponent> map, List<WGHubBuilding> buildings,
        List<Vector2i> lamps, WGDenLookPrototype look, WGDenHub hub, Queue<EntProtoId> keepers, Random random)
    {
        entMan.EnsureComponent<RoofComponent>(map);
        foreach (var building in buildings)
        {
            var lit = building.Use != WGHubLotUse.Shut || random.NextSingle() >= Dark;
            foreach (var made in PutUp(entMan, map, building, lit))
            {
                yield return made;
            }

            if (building.Use == WGHubLotUse.Shop && hub.Folk != WGHubFolk.PlayersOnly && Counter(building) is { } counter)
            {
                OpenShop(entMan, map, counter, keepers);
                yield return map;
                continue;
            }

            foreach (var made in Settle(entMan, map, building, look, hub.Folk, random))
            {
                yield return made;
            }

            yield return map;
        }

        foreach (var tile in lamps)
        {
            if (look.LampOut is { } broken && random.NextSingle() < look.LampsOut)
                entMan.SpawnAttachedTo(broken, Middle(map, tile));
            else if (look.Lamp is { } lamp)
                entMan.SpawnAttachedTo(lamp, Middle(map, tile));
            yield return map;
        }
    }

    private static IEnumerable<EntityUid> PutUp(IEntityManager entMan, Entity<MapGridComponent> map, WGHubBuilding building, bool lit)
    {
        var protos = IoCManager.Resolve<IPrototypeManager>();
        var tileDefs = IoCManager.Resolve<ITileDefinitionManager>();
        var decals = entMan.System<DecalSystem>();
        var roofs = entMan.System<SharedRoofSystem>();
        var (plot, origin, _) = building;
        entMan.System<SharedMapSystem>().SetTiles(map, map.Comp,
            plot.Floor.ConvertAll(tile => (origin + tile.At, new Tile(tileDefs[tile.Id].TileId, tile.Flags, tile.Variant, tile.RotationMirroring))));
        yield return map;

        foreach (var tile in plot.Roofed)
        {
            roofs.SetRoof((map, map.Comp, null), origin + tile, true);
        }

        yield return map;
        foreach (var decal in plot.Decals)
        {
            decals.TryAddDecal(decal.Id, new EntityCoordinates(map, origin + decal.At), out _, decal.Color, decal.Turn, decal.ZIndex, decal.Cleanable);
        }

        yield return map;
        foreach (var thing in plot.Things)
        {
            if (!lit && protos.Index<EntityPrototype>(thing.Id).Components.ContainsKey("PointLight"))
                continue;

            entMan.SpawnAttachedTo(thing.Id, new EntityCoordinates(map, origin + thing.At), rotation: thing.Turn);
            yield return map;
        }
    }

    /// <summary>
    /// Where a shopkeeper stands in a building: on free floor with room for a counter to the south of it and for a customer
    /// beyond that, as far from the front door as can be.
    /// </summary>
    private static Vector2i? Counter(WGHubBuilding building)
    {
        var free = Free(building);
        var doors = building.Plot.FrontDoors;
        var places = free.Where(tile => free.Contains(tile - new Vector2i(0, 1)) && free.Contains(tile - new Vector2i(0, 2))
                                        && (free.Contains(tile + new Vector2i(1, -1)) || free.Contains(tile + new Vector2i(-1, -1)))).ToList();
        if (places.Count == 0)
            return null;

        return building.Origin + places.OrderByDescending(tile => doors.Count == 0 ? 0 : doors.Min(door => (door - tile).LengthSquared)).ThenBy(tile => tile.X).ThenBy(tile => tile.Y).First();
    }

    /// <summary>The next keeper in line, behind a counter of their own.</summary>
    private static void OpenShop(IEntityManager entMan, EntityUid map, Vector2i tile, Queue<EntProtoId> keepers)
    {
        if (!keepers.TryDequeue(out var keeper))
            return;

        keepers.Enqueue(keeper);
        entMan.SpawnAttachedTo("TableWood", Middle(map, tile - new Vector2i(0, 1)));
        entMan.SpawnAttachedTo(keeper, Middle(map, tile));
    }

    /// <summary>Floor under a roof that nothing stands on.</summary>
    private static HashSet<Vector2i> Free(WGHubBuilding building)
    {
        var free = building.Plot.Roofed.ToHashSet();
        free.ExceptWith(building.Plot.Things.Select(thing => thing.At.Floored()));
        return free;
    }

    /// <summary>Puts the people of a building into it, on floor that nothing stands on. To dress one takes a while, so they come one by one.</summary>
    private static IEnumerable<EntityUid> Settle(IEntityManager entMan, EntityUid map, WGHubBuilding building, WGDenLookPrototype look, WGHubFolk folk, Random random)
    {
        if (look.Folk == null || folk == WGHubFolk.PlayersOnly || building.Use == WGHubLotUse.Shut || folk == WGHubFolk.Few && random.NextSingle() >= FewAtHome)
            yield break;

        var free = Free(building).OrderBy(tile => tile.X).ThenBy(tile => tile.Y).ToList();
        var most = building.Use == WGHubLotUse.Landmark ? 3 : building.Use == WGHubLotUse.Home ? 2 : 1;
        for (var left = random.Next(1, most + 1); left > 0 && free.Count > 0; left--)
        {
            var tile = free[random.Next(free.Count)];
            free.Remove(tile);
            foreach (var id in entMan.System<EntityTableSystem>().GetSpawns(look.Folk, random))
            {
                entMan.SpawnAttachedTo(id, Middle(map, building.Origin + tile));
                yield return map;
            }
        }
    }

    private static EntityCoordinates Middle(EntityUid map, Vector2i tile) => new(map, tile + new Vector2(0.5f, 0.5f));
}
