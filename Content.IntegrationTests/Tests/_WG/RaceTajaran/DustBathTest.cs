#nullable enable
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Liquids;
using Content.Server._WG.RaceTajaran;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Body.Components;
using Content.Server.Forensics;
using Content.Server.Parallax;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Planets;
using Content.Shared._WG.Warmth;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceTajaran;

/// <summary>
/// A bath dries, takes off fresh blood and in snow cools hot fur to normal. It leaves evidence, acid and dried blood
/// alone, needs natural ground and bare fur, and comes once every five minutes.
/// </summary>
[TestFixture]
[TestOf(typeof(WGDustBathSystem))]
public sealed class DustBathTest
{
    private const string Bather = "WGTestDustBather";
    private const float Normal = 311.76f;

    [TestPrototypes]
    private const string Prototypes = @"
- type: biomeTemplate
  id: WGTestDustSand
  layers:
  - !type:BiomeTileLayer
    tile: FloorDesert
    threshold: -1

- type: biomeTemplate
  id: WGTestDustSnow
  layers:
  - !type:BiomeTileLayer
    tile: FloorSnow
    threshold: -1

- type: biomeTemplate
  id: WGTestDustGrass
  layers:
  - !type:BiomeTileLayer
    tile: FloorPlanetGrass
    threshold: -1

- type: entity
  id: WGTestDustBather
  parent: MobTajaran
  components:
  - type: WGDustBath
    delay: 0.5
    skinCooling: 20 # enough to take the heated skin well under normal, if nothing stopped it there
";

    [TestCase("WGTestDustSand", false)]
    [TestCase("WGTestDustSnow", true)]
    public async Task DriesAndCleans(string template, bool cools)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var cat = await SetUp(pair, template);
        var coating = entMan.System<WGCoatingSystem>();
        var baths = entMan.System<WGDustBathSystem>();
        var transform = entMan.System<SharedTransformSystem>();

        await server.WaitAssertion(() =>
        {
            entMan.EnsureComponent<WGWarmthComponent>(cat).Wetness = 1f;
            entMan.EnsureComponent<ForensicsComponent>(cat).DNAs.Add("GUEST");
            coating.Stain(cat, Color.Red, WGFinish.Blood, 0.5f);
            Assert.That(Bloody(entMan, cat), Is.True, "Precondition: no blood on the fur.");
            entMan.System<TemperatureSystem>().ForceChangeTemperature(cat, Normal + 8f);

            Assert.That(baths.TryBathe(Bath(entMan, cat)), Is.True);
            Assert.That(entMan.System<StandingStateSystem>().IsDown(cat), Is.True, "rolled standing up");

            // Broken off, it starts no wait and cleans nothing.
            transform.SetCoordinates(cat, At(entMan, cat, new Vector2(6.5f, 6.5f)));
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(Bloody(entMan, cat), Is.True, "a broken off roll cleaned the fur");
            entMan.System<TemperatureSystem>().ForceChangeTemperature(cat, Normal + 8f);
            Assert.That(baths.TryBathe(Bath(entMan, cat)), Is.True, $"a broken off roll used the wait up, or the cat is down: {Cause(entMan, cat)}");
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            var skin = entMan.GetComponent<TemperatureComponent>(cat).CurrentTemperature;
            var normal = entMan.GetComponent<ThermalRegulatorComponent>(cat).NormalBodyTemperature;
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<WGWarmthComponent>(cat).Wetness, Is.LessThan(0.05f), "still wet");
                Assert.That(Bloody(entMan, cat), Is.False, "still bloody");
                Assert.That(entMan.GetComponent<ForensicsComponent>(cat).DNAs, Does.Contain("GUEST"), "the roll destroyed evidence");
                Assert.That(skin < normal + 1f, Is.EqualTo(cools), $"the skin is at {skin} K, normal is {normal} K");
                // The air takes a kelvin or two in the second after.
                Assert.That(skin, Is.GreaterThan(normal - 3f), "the roll cooled the cat below normal");
                Assert.That(entMan.GetComponent<WGDustBathComponent>(cat).Mark, Is.Not.Null, "the ground shows nothing");
                Assert.That(baths.TryBathe(Bath(entMan, cat)), Is.False, "bathed twice in five minutes");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NeverCoolsBelowNormal()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var cat = await SetUp(pair, "WGTestDustSnow");
        var before = 0f;

        await pair.Server.WaitAssertion(() =>
        {
            entMan.System<TemperatureSystem>().ForceChangeTemperature(cat, Normal - 5f);
            Assert.That(entMan.System<WGDustBathSystem>().TryBathe(Bath(entMan, cat)), Is.True);
            before = entMan.GetComponent<TemperatureComponent>(cat).CurrentTemperature;
        });
        await pair.RunSeconds(1);
        await pair.Server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<TemperatureComponent>(cat).CurrentTemperature, Is.GreaterThan(before - 5f)));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NeedsNaturalGroundAndBareFur()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var baths = entMan.System<WGDustBathSystem>();
        var sand = await SetUp(pair, "WGTestDustSand");
        var grass = await SetUp(pair, "WGTestDustGrass");
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            Assert.That(baths.TryBathe(Bath(entMan, grass)), Is.False, "rolled in grass");
            var indoors = entMan.SpawnAttachedTo(Bather, map.GridCoords);
            Assert.That(baths.TryBathe(Bath(entMan, indoors)), Is.False, "rolled on a hull");

            var suit = entMan.SpawnAttachedTo("ClothingOuterHardsuitBasic", entMan.GetComponent<TransformComponent>(sand).Coordinates);
            Assert.That(entMan.System<InventorySystem>().TryEquip(sand, suit, "outerClothing", silent: true, force: true), Is.True);
            Assert.That(baths.TryBathe(Bath(entMan, sand)), Is.False, "rolled in a pressure suit");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LeavesWhatIsNotFreshBlood()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var coating = entMan.System<WGCoatingSystem>();

        await server.WaitAssertion(() =>
        {
            var oily = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            coating.Stain(oily, Color.Black, WGFinish.Oil, 0.5f);
            Assert.That(coating.RubOffFresh(oily), Is.False);
            Assert.That(entMan.HasComponent<WGCoatingComponent>(oily), Is.True, "oil came off");

            var bloody = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            coating.Stain(bloody, Color.Red, WGFinish.Blood, 0.5f);
            var film = entMan.EnsureComponent<WGCoatingComponent>(bloody);
            film.Own = film.Own with { WetUntil = TimeSpan.Zero };
            film.FreshUntil = TimeSpan.Zero;
            Assert.That(coating.RubOffFresh(bloody), Is.False);
            Assert.That(film.Own.Coverage, Is.EqualTo(0.5f).Within(0.01f), "dried blood came off");

            // Wetting it again doesn't make it fresh. New blood does.
            coating.Stain(bloody, Color.White, WGFinish.Alcohol, 0.3f);
            Assert.That(coating.RubOffFresh(bloody), Is.False, "alcohol made dried blood fresh");
            coating.Stain(bloody, Color.Black, WGFinish.Oil, 0.1f);
            Assert.That(coating.RubOffFresh(bloody), Is.False, "oil made dried blood fresh");
            coating.Stain(bloody, Color.Red, WGFinish.Blood, 0.1f);
            Assert.That(coating.RubOffFresh(bloody), Is.True, "new blood doesn't come off");
            Left(bloody, 0.6f, "the bath took dried blood or oil with the new blood");
            Assert.That(coating.RubOffFresh(bloody), Is.False, "what was left counts as fresh");

            // However often it is bled on, or bathed.
            for (var i = 0; i < 3; i++)
                coating.Stain(bloody, Color.Red, WGFinish.Blood, 0.1f);
            coating.Stain(bloody, Color.White, WGFinish.Alcohol, 0.3f);
            Assert.That(coating.RubOffFresh(bloody), Is.True);
            Left(bloody, 0.6f, "bleeding on it again wore the dried blood away");

            // A wash takes the same share of all of it.
            coating.Stain(bloody, Color.Red, WGFinish.Blood, 0.2f);
            coating.Wash(bloody, 0.4f);
            Left(bloody, 0.4f, "precondition: half of the stain is washed off");
            Assert.That(coating.RubOffFresh(bloody), Is.True);
            Left(bloody, 0.3f, "a wash made dried blood fresh");

            // Passed on by hand, half of it dry, and half of that stays on the one who took it.
            var passed = entMan.SpawnAttachedTo("ClothingOuterCoatLab", map.GridCoords);
            coating.Stain(passed, Color.Red, WGFinish.Blood, 0.4f);
            var old = entMan.GetComponent<WGCoatingComponent>(passed);
            old.Own = old.Own with { WetUntil = TimeSpan.Zero };
            old.FreshUntil = TimeSpan.Zero;
            coating.Stain(passed, Color.Red, WGFinish.Blood, 0.4f);
            var taker = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(taker, passed), Is.True);
            Left(taker, 0.2f, "precondition: a quarter of the stain is passed on");
            Assert.That(coating.RubOffFresh(taker), Is.True);
            Left(taker, 0.1f, "dried blood passed on as fresh");
            Assert.That(Bloody(entMan, taker), Is.True);

            void Left(EntityUid on, float coverage, string why)
            {
                Assert.That(entMan.GetComponent<WGCoatingComponent>(on).Own.Coverage, Is.EqualTo(coverage).Within(0.01f), why);
            }

            // Picked up off a stained coat, blood brings its share of the oil along.
            var smeared = entMan.SpawnAttachedTo("ClothingOuterCoatLab", map.GridCoords);
            coating.Stain(smeared, Color.Black, WGFinish.Oil, 0.2f, "Oil");
            coating.Stain(smeared, Color.Red, WGFinish.Blood, 0.6f, "Blood");
            var holder = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(holder, smeared), Is.True);
            Assert.That(entMan.GetComponent<WGCoatingComponent>(holder).Own.Coverage, Is.EqualTo(0.2f).Within(0.01f));
            Assert.That(coating.RubOffFresh(holder), Is.True);
            var smear = entMan.GetComponent<WGCoatingComponent>(holder);
            Assert.That(smear.Own.Finish, Is.EqualTo(WGFinish.Oil), "the oil passed on as blood");
            Assert.That(smear.Own.Coverage, Is.EqualTo(0.05f).Within(0.01f));

            // Blood and oil in one stain: the blood goes and the oil shows.
            var mixed = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            coating.Stain(mixed, Color.Black, WGFinish.Oil, 0.2f, "Oil");
            coating.Stain(mixed, Color.Red, WGFinish.Blood, 0.6f, "Blood");
            Assert.That(coating.RubOffFresh(mixed), Is.True);
            var left = entMan.GetComponent<WGCoatingComponent>(mixed);
            Assert.That(left.Own.Finish, Is.EqualTo(WGFinish.Oil), "the oil went with the blood");
            Assert.That(left.Own.Coverage, Is.EqualTo(0.2f).Within(0.01f));
            Assert.That(left.Reagent, Is.EqualTo("Oil"));

            // A coat over the fur keeps its blood.
            var dressed = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var coat = entMan.SpawnAttachedTo("ClothingOuterCoatLab", map.GridCoords);
            Assert.That(entMan.System<InventorySystem>().TryEquip(dressed, coat, "outerClothing", silent: true, force: true), Is.True);
            coating.Stain(dressed, Color.Red, WGFinish.Blood, 0.5f);
            Assert.That(coating.RubOffFresh(dressed), Is.False);
            Assert.That(Bloody(entMan, coat), Is.True, "the bath cleaned a coat");

            // Acid over fresh blood: the film shows, burns on, and keeps the blood under it.
            var burning = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            coating.Stain(burning, Color.Red, WGFinish.Blood, 0.5f);
            entMan.System<ReactiveSystem>().DoEntityReaction(burning, new Solution("FluorosulfuricAcid", 5), ReactionMethod.Touch);
            var acid = entMan.GetComponent<WGAcidFilmComponent>(burning).Remaining;
            Assert.That(coating.RubOffFresh(burning), Is.False);
            Assert.That(entMan.GetComponent<WGAcidFilmComponent>(burning).Remaining, Is.EqualTo(acid), "acid came off for free");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A bather on a world of one kind of ground, with air to breathe, its first chunk loaded.</summary>
    private static async Task<EntityUid> SetUp(TestPair pair, string template)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = (await pair.CreateTestMap()).MapUid;
        EntityUid cat = default;
        await server.WaitPost(() =>
        {
            var biomes = server.System<BiomeSystem>();
            biomes.EnsurePlanet(map, server.ProtoMan.Index<BiomeTemplatePrototype>(template), 1);
            entMan.EnsureComponent<WGPlanetLayerComponent>(map);
            biomes.WgLoadChunk((map, entMan.GetComponent<BiomeComponent>(map), entMan.GetComponent<MapGridComponent>(map)), Vector2i.Zero);
            cat = entMan.SpawnAttachedTo(Bather, new EntityCoordinates(map, new Vector2(4.5f, 4.5f)));
            TajaranTestKit.Protect(entMan, cat);
        });
        await pair.RunTicksSync(5);

        // A body takes its first core temperature from its skin, so that has to happen before a test heats the skin. Its own
        // tick can wait, as a body with no player near it on a planet holds still.
        await server.WaitPost(() => entMan.System<WolfmedBodyTemperatureSystem>().Tick(cat, 1f));
        return cat;
    }

    private static Entity<WGDustBathComponent> Bath(IEntityManager entMan, EntityUid uid)
    {
        return (uid, entMan.GetComponent<WGDustBathComponent>(uid));
    }

    private static WolfmedCause? Cause(IEntityManager entMan, EntityUid uid)
    {
        return entMan.TryGetComponent<WolfmedConsciousnessComponent>(uid, out var consciousness) ? consciousness.Cause : null;
    }

    private static EntityCoordinates At(IEntityManager entMan, EntityUid uid, Vector2 position)
    {
        return new EntityCoordinates(entMan.GetComponent<TransformComponent>(uid).ParentUid, position);
    }

    private static bool Bloody(IEntityManager entMan, EntityUid uid)
    {
        return entMan.TryGetComponent<WGCoatingComponent>(uid, out var coat)
               && coat.Visible is { Finish: WGFinish.Blood, Coverage: > 0f };
    }
}