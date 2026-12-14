#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Bounds;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.PlanetPois;
using Content.Shared._WG.Planets;
using Content.Shared._WG.Rests;
using Robust.Shared.ContentPack;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Parallax.Biomes.Layers;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Rests;

/// <summary>The pocket worlds have ruins, and Vestigia has the Helios that fell on it.</summary>
[TestFixture]
public sealed class PocketRuinsTest
{
    private const string Vestigia = "WGSurfaceVestigia";
    private const string Helios = "/Maps/_WG/Rests/helios_ruin.yml";
    private const int Radius = 192;

    /// <summary>
    /// Every landable pocket world rolls ruins from a table whose maps exist, with no camps, residents, vehicles or
    /// roads.
    /// </summary>
    [Test]
    public async Task EveryPocketWorldHasRuins()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var resources = server.ResolveDependency<IResourceManager>();

        await server.WaitAssertion(() =>
        {
            var surfaces = proto.EnumeratePrototypes<WGPlanetSurfacePrototype>().ToDictionary(s => s.PlanetType.Id);
            var checkedWorlds = 0;
            foreach (var pocket in proto.EnumeratePrototypes<WGPocketPrototype>())
            {
                foreach (var world in proto.Index(pocket.System).Planets)
                {
                    // Vallum's ground is all trenches and its own war (TrenchWar); it rolls no sites.
                    if (!surfaces.TryGetValue(world.Planet.Id, out var surface) || surface.ID == "WGSurfaceVallum")
                        continue;

                    Assert.That(surface.Pois, Is.Not.Null, $"{surface.ID} has no ruins.");
                    var table = proto.Index(surface.Pois!.Value);
                    Assert.Multiple(() =>
                    {
                        Assert.That(table.Entries, Is.Not.Empty, $"{table.ID} lists nothing.");
                        Assert.That(table.Camps, Is.Empty, $"{table.ID}: somebody lives there.");
                        Assert.That(table.Residents, Is.Null, $"{table.ID}: somebody lives there.");
                        Assert.That(table.Roads, Is.Null, $"{table.ID}: somebody built roads.");
                        Assert.That(table.Entries.Sum(e => e.MinCount), Is.LessThanOrEqualTo(table.MaxCount),
                            $"{table.ID} guarantees more sites than it may place.");
                    });
                    foreach (var entry in table.Entries)
                    {
                        Assert.That(entry.Dungeon != null || entry.MapPath != null, Is.True);
                        if (entry.MapPath != null)
                            Assert.That(resources.ContentFileExists(new ResPath(entry.MapPath)), Is.True, $"{table.ID}: {entry.MapPath} is missing.");
                        if (entry.Below != null)
                            Assert.That(resources.ContentFileExists(new ResPath(entry.Below)), Is.True, $"{table.ID}: {entry.Below} is missing.");
                    }

                    // Named hulls of whoever was lost there, every one of them a ship that can be loaded.
                    Assert.That(table.Derelicts, Is.Not.Null, $"{table.ID} has no derelicts.");
                    Assert.That(proto.HasIndex(table.Derelicts!.Theme), Is.True, $"{table.ID}: unknown derelict theme.");
                    Assert.That(table.Derelicts.Vessels, Is.Not.Empty, $"{table.ID}: its derelicts name no hulls.");
                    foreach (var hull in table.Derelicts.Vessels)
                    {
                        Assert.That(proto.TryIndex<VesselPrototype>(hull, out var vessel), Is.True, $"{table.ID}: no vessel {hull}.");
                        Assert.That(resources.ContentFileExists(vessel!.ShuttlePath), Is.True, $"{table.ID}: {hull} has no grid.");
                    }

                    // Wildlife of its own: its biome places a spawner that is this world's and no other's.
                    var name = surface.ID["WGSurface".Length..];
                    var biome = proto.Index<BiomeTemplatePrototype>($"WGBiome{name}");
                    var own = biome.Layers.OfType<BiomeEntityLayer>().SelectMany(layer => layer.Entities)
                        .Select(id => id.ToString()).Where(id => id.StartsWith($"WGFauna{name}")).ToList();
                    Assert.That(own, Is.Not.Empty, $"{surface.ID} has no wildlife of its own.");
                    foreach (var spawner in own)
                    {
                        Assert.That(proto.Index<EntityPrototype>(spawner).Components.ContainsKey("WGPlanetFaunaSpawner"), Is.True,
                            $"{spawner} is not a wildlife spawner.");
                    }

                    checkedWorlds++;
                }
            }

            Assert.That(checkedWorlds, Is.GreaterThanOrEqualTo(6));
            var helios = proto.Index<WGPlanetPoiTablePrototype>("WGPoisVestigia").Entries.First(e => e.MapPath == Helios);
            Assert.That(helios.MinCount, Is.EqualTo(1), "Vestigia may roll no fallen fortress.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Amoena's spawners stand wherever the borrowed meadow would put Verda's, by matching noise; fails if the meadow's
    /// layers are retuned.
    /// </summary>
    [Test]
    public async Task NothingOnAmoenaBites()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            var biomes = server.System<Content.Server.Parallax.BiomeSystem>();
            var layers = proto.Index<BiomeTemplatePrototype>("WGBiomeAmoena").Layers;
            var found = new Dictionary<string, int>();
            foreach (var seed in new[] { 1, 77, 4242 })
            {
                for (var x = -140; x < 140; x++)
                {
                    for (var y = -140; y < 140; y++)
                    {
                        var at = new Vector2i(x, y);
                        if (!biomes.TryGetBiomeTile(at, layers, seed, (Entity<Robust.Shared.Map.Components.MapGridComponent>?) null, out var tile))
                            continue;
                        if (biomes.TryGetEntity(at, layers, tile.Value, seed, (Entity<Robust.Shared.Map.Components.MapGridComponent>?) null, out var entity))
                            found[entity] = found.GetValueOrDefault(entity) + 1;
                    }
                }
            }

            TestContext.Out.WriteLine(string.Join(", ", found.Where(pair => pair.Key.StartsWith("WGFauna")).Select(pair => $"{pair.Key} {pair.Value}")));
            foreach (var borrowed in new[] { "WGFaunaVerdaMeadow", "WGFaunaVerdaWoods", "WGFaunaVerdaBees", "WGFaunaVerdaGrass" })
            {
                Assert.That(found.ContainsKey(borrowed), Is.False, $"{borrowed} still stands on Amoena.");
            }

            Assert.That(found.GetValueOrDefault("WGFaunaAmoena"), Is.GreaterThan(0), "Amoena has no animals of its own.");
            Assert.That(found.GetValueOrDefault("WGFaunaAmoenaFlowers"), Is.GreaterThan(0), "Amoena has no butterflies.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>On a Vestigia of its real size the fallen fortress finds room among the cavern mouths and is laid whole.</summary>
    [TestCase(11)]
    [TestCase(2907)]
    public async Task HeliosFallsOnVestigia(int seed)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();

        await PlanetFixture.EnableFeature(pair);
        var layers = new List<EntityUid>();
        var holds = new List<Task>();
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PlanetCVars.Bounds, true);
            server.CfgMan.SetCVar(PlanetCVars.Radius, Radius);
            server.ResolveDependency<Robust.Shared.Random.IRobustRandom>().SetSeed(seed);
            var surface = proto.Index<WGPlanetSurfacePrototype>(Vestigia);
            var network = server.System<WGPlanetNetworkSystem>().BuildNetwork(surface, Vector2.Zero, Vestigia, null);
            Assert.That(network, Is.Not.Null);
            layers.AddRange(entMan.GetComponent<WGPlanetNetworkComponent>(network!.Value).Layers);

            var starting = new WGPlanetPreloadStartingEvent(layers[0], Vector2.Zero, Radius, holds);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref starting);
        });

        try
        {
            for (var attempt = 0; attempt < 1500 && holds.Any(hold => !hold.IsCompleted); attempt++)
                await pair.RunTicksSync(10);

            Assert.That(holds.All(hold => hold.IsCompletedSuccessfully), Is.True, "Vestigia's ruins were not laid.");

            await server.WaitAssertion(() =>
            {
                var record = entMan.GetComponent<WGPlanetPoiComponent>(layers[0]);
                TestContext.Out.WriteLine($"sites: {string.Join(", ", record.Sites.Select(s => $"{s.Name} at {s.Origin} ({s.TileCount} tiles)"))}");
                var fortress = record.Sites.FirstOrDefault(site => site.MapPath == Helios);
                Assert.That(fortress, Is.Not.Null, "The fallen fortress found no room on Vestigia.");
                Assert.That(fortress!.TileCount, Is.GreaterThan(2000), "The fallen fortress was laid in part.");
                Assert.That(record.Sites.Count, Is.GreaterThanOrEqualTo(3));
            });
        }
        finally
        {
            await PlanetFixture.Teardown(pair, layers);
        }

        await pair.CleanReturnAsync();
    }
}
