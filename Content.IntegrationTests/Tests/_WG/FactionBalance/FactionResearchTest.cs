using System.Collections.Generic;
using Content.Server._NF.GameRule;
using Content.Server.Research.Components;
using Content.Server.Research.Systems;
using Content.Shared.Prototypes;
using Content.Shared.Research.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.FactionBalance;

/// <summary>Checks that every faction station's research earns the same on its own, and that nothing claims points it can't pay.</summary>
[TestFixture]
public sealed class FactionResearchTest
{
    /// <summary>What a faction station's own data farm pays a second.</summary>
    private const int StationPointsPerSecond = 35;

    [TestCase("HeliosFortress")]
    [TestCase("Hokkaido")]
    [TestCase("TSFMCHalcyon")]
    [TestCase("USSPCamelot")]
    [TestCase("WGAsfLantern")]
    public async Task FactionStationsEarnTheSame(string poi)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.ResolveDependency<IEntityManager>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var loader = entities.System<MapLoaderSystem>();
        var maps = entities.System<SharedMapSystem>();
        MapId mapId = default;
        EntityUid grid = default;

        await server.WaitAssertion(() =>
        {
            maps.CreateMap(out mapId);
            var station = prototypes.Index<PointOfInterestPrototype>(poi);
            Assert.That(loader.TryLoadGrid(mapId, station.GridPath, out var loaded), Is.True, $"{poi} loads as a grid.");
            grid = loaded!.Value.Owner;
        });

        // APC supply ramps up over several seconds.
        await server.WaitRunTicks(1800);

        await server.WaitAssertion(() =>
        {
            var research = entities.System<ResearchSystem>();
            var servers = 0;
            var query = entities.EntityQueryEnumerator<ResearchServerComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var comp, out var xform))
            {
                if (xform.GridUid != grid)
                    continue;

                servers++;
                Assert.That(research.GetPointsPerSecond(uid, comp), Is.EqualTo(StationPointsPerSecond),
                    $"{entities.ToPrettyString(uid)} on {poi} earns a different rate from the other factions.");
                Assert.That(comp.Points, Is.Positive, $"{entities.ToPrettyString(uid)} on {poi} has banked nothing.");
            }

            Assert.That(servers, Is.EqualTo(1), $"{poi} should have one research server.");
            maps.DeleteMap(mapId);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A server only counts the points of its clients, so a point source that isn't one never pays.</summary>
    [Test]
    public async Task PointSourcesAreClients()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var dead = new List<string>();
            foreach (var proto in prototypes.EnumeratePrototypes<EntityPrototype>())
            {
                if (!proto.Abstract && proto.HasComponent<ResearchPointSourceComponent>(factory)
                    && !proto.HasComponent<ResearchClientComponent>(factory))
                    dead.Add(proto.ID);
            }

            Assert.That(dead, Is.Empty, "Point sources no research server counts: " + string.Join(", ", dead));
        });

        await pair.CleanReturnAsync();
    }
}
