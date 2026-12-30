#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.Shipyard;
using Content.Server.Atmos.Components;
using Content.Shared._FarHorizons.Power.Generation.FissionGenerator;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Shipyard;

/// <summary>
/// Report 3139: a ship bought back used still held its old engine pipes, which knocked the new pipes and then the engine
/// loose.
/// </summary>
[TestFixture]
public sealed class UsedShipEnginePipeTest
{
    /// <param name="carried">Copy the pipes too, as listings made before they were left out did.</param>
    [TestCase(false)]
    [TestCase(true)]
    public async Task ReactorAndTurbineStayBoltedOnAUsedShip(bool carried)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var shipyard = entMan.System<ShipyardSystem>();
        EntityUid grid = default, turbine = default, reactor = default;
        EntityUid? loaded = null;

        await server.WaitPost(() =>
        {
            grid = entMan.System<SharedMapSystem>().CreateGridEntity(map.MapId).Owner;
            DrydockTest.SetFloor(pair, grid, 12);
            entMan.EnsureComponent<GridAtmosphereComponent>(grid);
            turbine = DrydockTest.SpawnAnchored(pair, grid, "TurbineSmall", new Vector2i(3, 3));
            reactor = DrydockTest.SpawnAnchored(pair, grid, "NuclearReactorSmall", new Vector2i(8, 8));
        });
        for (var tick = 0; tick < 600 && !(HasPipes(entMan, turbine) && HasPipes(entMan, reactor)); tick++)
            await pair.RunTicksSync(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(HasPipes(entMan, turbine), Is.True, "Precondition: the turbine has its pipes.");
            Assert.That(HasPipes(entMan, reactor), Is.True, "Precondition: the reactor has its pipes.");

            var carry = entMan.System<UsedShipMarketSystem>().GetUnsavableAboard(grid);
            if (carried)
                carry.AddRange(Aboard(entMan, grid, "TurbineGasPipe", "ReactorGasPipe"));

            Assert.That(shipyard.TrySaveShip(grid, carry, out var data), Is.True, "The ship should copy.");
            entMan.DeleteEntity(grid);
            Assert.That(shipyard.TryAddSavedShip(data!, out loaded), Is.True, "The copy should load.");
            entMan.System<UsedShipReinitSystem>().ReinitLoadedShip(loaded!.Value);
        });
        bool Ready()
        {
            var engines = Aboard(entMan, loaded!.Value, "TurbineSmall", "NuclearReactorSmall");
            return engines.Count == 2 && engines.TrueForAll(engine => HasPipes(entMan, engine));
        }

        for (var tick = 0; tick < 600 && !Ready(); tick++)
            await pair.RunTicksSync(1);
        Assert.That(Ready(), Is.True, "Precondition: both engines came with the copy and put their pipes out.");

        // The engines have to stay bolted on with their pipes out, so a few more atmos updates have to pass.
        await pair.RunTicksSync(90);

        await server.WaitAssertion(() =>
        {
            var engines = Aboard(entMan, loaded!.Value, "TurbineSmall", "NuclearReactorSmall");
            Assert.That(engines, Has.Count.EqualTo(2), "Precondition: both engines came with the copy.");
            foreach (var engine in engines)
            {
                Assert.That(entMan.GetComponent<TransformComponent>(engine).Anchored, Is.True, "An engine came loose.");
                Assert.That(HasPipes(entMan, engine), Is.True, "An engine never put its pipes out.");
            }

            Assert.That(Aboard(entMan, loaded.Value, "TurbineGasPipe"), Has.Count.EqualTo(2),
                "The turbine should have its own two pipes and no others.");
            Assert.That(Aboard(entMan, loaded.Value, "ReactorGasPipe"), Has.Count.EqualTo(2),
                "The reactor should have its own two pipes and no others.");
            entMan.DeleteEntity(loaded.Value);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Whether a turbine or reactor has put out both of its pipes.</summary>
    private static bool HasPipes(IEntityManager entMan, EntityUid engine)
    {
        var (inlet, outlet) = entMan.TryGetComponent(engine, out TurbineComponent? turbine)
            ? (turbine.InletEnt, turbine.OutletEnt)
            : (entMan.GetComponent<NuclearReactorComponent>(engine).InletEnt, entMan.GetComponent<NuclearReactorComponent>(engine).OutletEnt);
        return entMan.EntityExists(inlet) && entMan.EntityExists(outlet);
    }

    /// <summary>The grid's children made from any of the prototypes.</summary>
    private static List<EntityUid> Aboard(IEntityManager entMan, EntityUid grid, params string[] prototypes)
    {
        var found = new List<EntityUid>();
        var children = entMan.GetComponent<TransformComponent>(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (entMan.GetComponent<MetaDataComponent>(child).EntityPrototype?.ID is { } id && Array.IndexOf(prototypes, id) >= 0)
                found.Add(child);
        }

        return found;
    }
}
