#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.Shared._WG.Planets;
using Content.Shared._WG.Rests;
using Content.Shared.Guidebook;
using Content.Shared.Paper;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.LostWorlds;

/// <summary>The lost worlds' found records have their words, their page in the lore book, and places to be found.</summary>
[TestFixture]
public sealed class LostWorldsRecordTest
{
    private const string Record = "WGLostWorldsScrap";
    private const string Page = "WGLoreLostWorlds";

    /// <summary>Every record's paper names a Fluent string that exists, and the lore book has their page under Forbidden.</summary>
    [Test]
    public async Task EveryRecordHasItsWords()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();
        var loc = server.ResolveDependency<ILocalizationManager>();

        await server.WaitAssertion(() =>
        {
            var records = proto.EnumeratePrototypes<EntityPrototype>()
                .Where(e => !e.Abstract && e.ID.StartsWith(Record) && e.TryGetComponent<PaperComponent>(out _, factory))
                .ToList();
            Assert.That(records, Has.Count.GreaterThanOrEqualTo(30), "The records are missing.");
            Assert.Multiple(() =>
            {
                foreach (var record in records)
                {
                    record.TryGetComponent<PaperComponent>(out var paper, factory);
                    Assert.That(loc.TryGetString(paper!.Content, out var words), $"{record.ID} names no string: {paper.Content}");
                    Assert.That(words, Has.Length.GreaterThan(40), $"{record.ID} says almost nothing.");
                }
            });

            Assert.That(proto.HasIndex<GuideEntryPrototype>(Page), "The lore book has no page for the lost worlds.");
            Assert.That(proto.Index<GuideEntryPrototype>("WGLoreForbidden").Children.Select(c => c.Id), Does.Contain(Page));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Every pocket world a ship can land on, but Vallum, has records of its own lying on its ground.</summary>
    [Test]
    public async Task EveryLandableWorldHasRecords()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            var surfaces = proto.EnumeratePrototypes<WGPlanetSurfacePrototype>().ToDictionary(s => s.PlanetType.Id);
            var worlds = 0;
            foreach (var pocket in proto.EnumeratePrototypes<WGPocketPrototype>())
            {
                foreach (var world in proto.Index(pocket.System).Planets)
                {
                    // Vallum's are in its dugouts, laid by its biome.
                    if (!surfaces.TryGetValue(world.Planet.Id, out var surface) || surface.Pois is not { } pois)
                        continue;

                    var found = proto.Index(pois).Roamers.Count(r => r.Id.Id.StartsWith(Record));
                    Assert.That(found, Is.GreaterThanOrEqualTo(2), $"{surface.ID} has no records of its own.");
                    worlds++;
                }
            }

            Assert.That(worlds, Is.GreaterThanOrEqualTo(6));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A spawner leaves one record of its pool where it stood.</summary>
    [Test]
    public async Task SpawnerLeavesARecord()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;

        await server.WaitPost(() => entities.SpawnEntity("WGLostWorldsScrapSpawnerSector", map.GridCoords));
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var left = 0;
            var query = entities.EntityQueryEnumerator<PaperComponent, MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out _, out var meta, out var xform))
            {
                if (xform.MapID == map.MapId && meta.EntityPrototype?.ID.StartsWith(Record) == true)
                    left++;
            }

            Assert.That(left, Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A letter names a world that exists and an answer no table hands out, and is answered only on that world's
    /// ground.
    /// </summary>
    [Test]
    public async Task LettersNameAWorldAndAnAnswer()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var loc = server.ResolveDependency<ILocalizationManager>();

        await server.WaitAssertion(() =>
        {
            var letters = 0;
            foreach (var record in proto.EnumeratePrototypes<EntityPrototype>())
            {
                if (!record.TryGetComponent<Content.Server._WG.LostWorlds.WGLostWorldsLetterComponent>(out var letter, entities.ComponentFactory))
                    continue;

                letters++;
                Assert.That(proto.HasIndex(letter.World), Is.True, $"{record.ID} is addressed to a world that does not exist.");
                Assert.That(proto.TryIndex<EntityPrototype>(letter.Reply, out var reply), Is.True, $"{record.ID} has no answer.");
                Assert.That(reply!.TryGetComponent<PaperComponent>(out var paper, entities.ComponentFactory), Is.True);
                Assert.That(loc.GetString(paper!.Content).Length, Is.GreaterThan(40), $"{reply.ID} says nothing.");
            }

            Assert.That(letters, Is.GreaterThanOrEqualTo(3));

            // On an ordinary deck it is only a letter.
            var system = entities.System<Content.Server._WG.LostWorlds.WGLostWorldsLetterSystem>();
            Assert.That(system.IsGroundOf(map.MapUid, "WGSurfaceFracta"), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
