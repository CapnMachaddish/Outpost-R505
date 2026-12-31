#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Botany;
using Content.Server.Botany.Components;
using Content.Server.Decals;
using Content.Server.NodeContainer.NodeGroups;
using Content.Server.NodeContainer.Nodes;
using Content.Server.Power.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Decals;
using Content.Shared.DeviceLinking;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.NodeContainer;
using Content.Shared.Paper;
using Content.Shared.Stacks;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Shards;

/// <summary>
/// A small powered hut in the middle of a zone, with one of everything that is known to be hard to save, and a way to
/// write down what a zone looks like so that two moments can be compared.
/// </summary>
public sealed class ShardColony(RobustIntegrationTest.ServerIntegrationInstance server)
{
    private const int Core = 18;

    private IEntityManager Ents => server.EntMan;
    private T Sys<T>() where T : EntitySystem => server.System<T>();

    public string Proto(EntityUid uid) => Ents.GetComponentOrNull<MetaDataComponent>(uid)?.EntityPrototype?.ID ?? "";

    public EntityUid Put(EntityUid map, string proto, float x, float y)
    {
        return Ents.SpawnAttachedTo(proto, new EntityCoordinates(map, new Vector2(x + 0.5f, y + 0.5f)));
    }

    /// <summary>Sets a small ship down beside the colony, with three pipes that join up.</summary>
    public void Land(EntityUid map)
    {
        var steel = new Tile(server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"].TileId);
        var ship = Sys<SharedMapSystem>().CreateGridEntity(map);
        Sys<SharedTransformSystem>().SetLocalPosition(ship.Owner, new Vector2(14, -14));
        for (var y = 0; y < 3; y++)
        {
            Sys<SharedMapSystem>().SetTile(ship.Owner, ship.Comp, new Vector2i(0, y), steel);
            Put(ship.Owner, "GasPipeStraight", 0, y);
        }
    }

    /// <summary>Everything on a map, containers and all, parents first.</summary>
    public List<EntityUid> On(EntityUid map)
    {
        var found = new List<EntityUid>();
        var open = new Queue<EntityUid>();
        open.Enqueue(map);
        while (open.TryDequeue(out var uid))
        {
            var children = Ents.GetComponent<TransformComponent>(uid).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                found.Add(child);
                open.Enqueue(child);
            }
        }

        return found;
    }

    public void Build(EntityUid map)
    {
        var maps = Sys<SharedMapSystem>();
        var grid = Ents.GetComponent<MapGridComponent>(map);
        foreach (var uid in On(map).Where(uid => Proto(uid) != "" && !Ents.Deleted(uid)))
        {
            var at = Ents.GetComponent<TransformComponent>(uid).LocalPosition;
            if (Math.Abs(at.X) < Core && Math.Abs(at.Y) < Core)
                Ents.DeleteEntity(uid);
        }

        var steel = new Tile(server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"].TileId);
        Ents.EnsureComponent<RoofComponent>(map);
        for (var x = -6; x <= 6; x++)
        for (var y = -6; y <= 6; y++)
        {
            maps.SetTile(map, grid, new Vector2i(x, y), steel);
            Sys<SharedRoofSystem>().SetRoof((map, grid, null), new Vector2i(x, y), true);
            if (Math.Abs(x) == 6 || Math.Abs(y) == 6)
                Put(map, x == 0 && y == -6 ? "Airlock" : "WallSolid", x, y);
        }

        Put(map, "GeneratorBasic", -4, 4);
        for (var x = -4; x <= -2; x++)
            Put(map, "CableHV", x, 4);
        Put(map, "SubstationBasic", -2, 4);
        for (var x = -2; x <= 0; x++)
            Put(map, "CableMV", x, 4);
        Put(map, "APCBasic", 0, 4);
        for (var x = 0; x <= 4; x++)
            Put(map, "CableApcExtension", x, 4);
        Put(map, "PoweredSmallLight", 4, 4);
        Put(map, "Autolathe", 2, 2);
        for (var y = -2; y <= 2; y++)
            Put(map, "GasPipeStraight", -5, y);
        Put(map, "hydroponicsTray", -3, 0);
        Put(map, "OxygenCanister", -3, -3);
        Put(map, "Bonfire", 10, -10);
        Put(map, "Log", 9.3f, 2.2f);
        Sys<SharedDeviceLinkSystem>().LinkDefaults(null, Put(map, "SignalButton", 8, 0), Put(map, "BlastDoor", 12, 0));
        Sys<DecalSystem>().TryAddDecal("Arrows", new EntityCoordinates(map, new Vector2(1f, 1f)), out _);

        var steelSheets = Put(map, "SheetSteel", 3, -3);
        Sys<SharedStackSystem>().SetCount(steelSheets, 17);
        var beaker = Put(map, "Beaker", 3, -3);
        if (Sys<SharedSolutionContainerSystem>().TryGetSolution(beaker, "beaker", out var water, out _))
            Sys<SharedSolutionContainerSystem>().TryAddReagent(water.Value, "Water", 30, out _);
        var paper = Put(map, "Paper", 3, -3);
        Sys<PaperSystem>().SetContent((paper, Ents.GetComponent<PaperComponent>(paper)), "the stone hums");
        var bag = Put(map, "ClothingBackpack", 3, -3);
        Sys<SharedStorageSystem>().Insert(bag, Put(map, "Crowbar", 3, -3), out _, playSound: false);
        Fill(Put(map, "LockerSteel", 3, -3), Put(map, "Wrench", 3, -3), steelSheets, beaker, paper, bag);
        Fill(Put(map, "CrateGenericSteel", 4, 0), Put(map, "Screwdriver", 4, 0));

        // The engine saves no creatures. They must neither come along nor stop the rest.
        Put(map, "MobCow", 13, 13);
    }

    private void Fill(EntityUid holder, params EntityUid[] things)
    {
        foreach (var thing in things)
        {
            Sys<SharedEntityStorageSystem>().Insert(thing, holder);
        }
    }

    /// <summary>State that only shows once the colony has run for a while.</summary>
    public void Touch(EntityUid map)
    {
        foreach (var uid in On(map))
        {
            switch (Proto(uid))
            {
                case "GasPipeStraight" when Pipe(uid) is { } gas && gas.TotalMoles < 1:
                    gas.AdjustMoles(0, 50);
                    break;
                case "hydroponicsTray" when Ents.TryGetComponent(uid, out PlantHolderComponent? plant):
                    plant.Seed = server.ProtoMan.Index<SeedPrototype>("carrots");
                    plant.Age = 3;
                    plant.Health = 40;
                    break;
                case "WallSolid" when Ents.GetComponent<TransformComponent>(uid).LocalPosition is { X: 6.5f, Y: 6.5f }:
                    Sys<DamageableSystem>().TryChangeDamage(uid,
                        new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 60), true);
                    break;
            }
        }

        for (var x = -5; x <= 5; x++)
        for (var y = -5; y <= 5; y++)
        {
            if (Sys<AtmosphereSystem>().GetTileMixture(map, map, new Vector2i(x, y), true) is { Immutable: false } air)
                air.Temperature = 330;
        }
    }

    private Content.Shared.Atmos.GasMixture? Pipe(EntityUid uid)
    {
        return Ents.TryGetComponent(uid, out NodeContainerComponent? nodes)
            ? nodes.Nodes.Values.OfType<PipeNode>().FirstOrDefault(node => node.NodeGroup is PipeNet)?.Air
            : null;
    }

    /// <summary>Covers 50 by 50 tiles with floor and two things on each, so the zone is a big one.</summary>
    public void BuildMore(EntityUid map)
    {
        var grid = Ents.GetComponent<MapGridComponent>(map);
        var steel = new Tile(server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"].TileId);
        for (var x = 20; x < 70; x++)
        for (var y = 20; y < 70; y++)
        {
            Sys<SharedMapSystem>().SetTile(map, grid, new Vector2i(x, y), steel);
            var wall = x % 10 == 0 || y % 10 == 0;
            Put(map, "CableApcExtension", x, y);
            Put(map, wall ? "WallSolid" : (x * 7 + y) % 5 == 0 ? "LockerSteel" : "Table", x, y);
            if (!wall)
                Put(map, (x + y) % 2 == 0 ? "Crowbar" : "SheetSteel", x, y);
        }
    }

    /// <summary>Every thing that can be saved, one line for each, with where it is and what matters about it.</summary>
    public Dictionary<string, int> Things(EntityUid map)
    {
        var things = new Dictionary<string, int>();
        var left = new HashSet<EntityUid>();
        foreach (var uid in On(map))
        {
            var xform = Ents.GetComponent<TransformComponent>(uid);
            var meta = Ents.GetComponent<MetaDataComponent>(uid);
            if (left.Contains(xform.ParentUid) || meta.EntityPrototype is { MapSavable: false })
            {
                left.Add(uid);
                continue;
            }

            var line = new StringBuilder($"{Proto(uid)} at {xform.LocalPosition.X:0.00},{xform.LocalPosition.Y:0.00} turned {xform.LocalRotation.Theta:0.00}");
            if (xform.Anchored)
                line.Append(" anchored");
            if (Sys<SharedContainerSystem>().TryGetContainingContainer((uid, xform, meta), out var container))
                line.Append($" in {Proto(container.Owner)}/{container.ID}");
            else if (xform.ParentUid != map)
                line.Append($" on {Proto(xform.ParentUid)}");
            if (Ents.TryGetComponent(uid, out StackComponent? stack))
                line.Append($" x{stack.Count}");
            if (Ents.TryGetComponent(uid, out PaperComponent? paper) && paper.Content != "")
                line.Append($" '{paper.Content}'");
            if (Ents.TryGetComponent(uid, out DamageableComponent? damage) && damage.TotalDamage > 0)
                line.Append($" hurt {damage.TotalDamage}");
            if (Proto(uid) == "Beaker" && Sys<SharedSolutionContainerSystem>().TryGetSolution(uid, "beaker", out _, out var held))
                line.Append($" with {held.Volume}");
            var key = line.ToString();
            things[key] = things.GetValueOrDefault(key) + 1;
        }

        return things;
    }

    /// <summary>What a zone is like beside the things in it.</summary>
    public SortedDictionary<string, string> State(EntityUid map)
    {
        var state = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var grid = Ents.GetComponent<MapGridComponent>(map);
        var all = On(map);
        state["tiles"] = Sys<SharedMapSystem>().GetAllTiles(map, grid).Count().ToString();
        state["lit"] = all.Count(uid => Proto(uid) == "PoweredSmallLight" && Ents.TryGetComponent(uid, out ApcPowerReceiverComponent? power) && power.Powered).ToString();
        var nets = all.Where(uid => Proto(uid) == "GasPipeStraight" && Ents.HasComponent<NodeContainerComponent>(uid))
            .SelectMany(uid => Ents.GetComponent<NodeContainerComponent>(uid).Nodes.Values.OfType<PipeNode>())
            .Select(node => node.NodeGroup).OfType<PipeNet>().Distinct().ToList();
        state["pipe networks"] = string.Join(", ", nets.Select(net => $"{net.Air.Volume:0} l").Order());
        state["moles in the pipes"] = nets.Sum(net => net.Air.TotalMoles).ToString("0");
        state["plant"] = all.Where(uid => Proto(uid) == "hydroponicsTray").Select(uid => Ents.GetComponent<PlantHolderComponent>(uid).Seed?.Name).FirstOrDefault() ?? "none";
        state["button opens"] = string.Join(",", all.Where(uid => Proto(uid) == "SignalButton")
            .SelectMany(uid => Ents.GetComponent<DeviceLinkSourceComponent>(uid).LinkedPorts.Keys).Select(Proto));
        state["decals"] = Ents.TryGetComponent(map, out DecalGridComponent? decals) ? decals.ChunkCollection.ChunkCollection.Values.Sum(chunk => chunk.Decals.Count).ToString() : "none";
        state["roof"] = Sys<SharedRoofSystem>().IsRooved((map, grid, Ents.GetComponent<RoofComponent>(map)), Vector2i.Zero).ToString();
        var room = Sys<AtmosphereSystem>().GetTileMixture(map, map, new Vector2i(1, -1), true);
        state["room air"] = room == null ? "none" : $"{room.TotalMoles:0} moles, {(room.Temperature > 310 ? "warm" : "cold")}, {(room.Immutable ? "the planet's" : "its own")}";
        state["paused"] = Ents.GetComponent<MetaDataComponent>(map).EntityPaused.ToString();
        return state;
    }

    /// <summary>What differs between two lists of things, for a message a person can read.</summary>
    public static string Difference(Dictionary<string, int> before, Dictionary<string, int> after)
    {
        var lines = before.Keys.Union(after.Keys)
            .Select(key => (key, was: before.GetValueOrDefault(key), now: after.GetValueOrDefault(key)))
            .Where(line => line.was != line.now)
            .Select(line => $"{line.was} -> {line.now}  {line.key}")
            .ToList();
        return lines.Count == 0 ? "" : $"{lines.Count} differ:\n" + string.Join("\n", lines.Take(20));
    }
}
