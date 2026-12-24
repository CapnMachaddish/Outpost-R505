#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.RaceTajaran;
using Content.Server.Forensics;
using Content.Shared._EinsteinEngines.Language.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.RaceTajaran;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceTajaran;

/// <summary>Signs are few, anyone sees and removes them, and only those who know a Tajaran language read them.</summary>
[TestFixture]
[TestOf(typeof(WGCaravanSignSystem))]
public sealed class CaravanSignTest
{
    private const string Scratcher = "WGTestCaravanScratcher";
    private const string Splat = "WGTestCaravanSplat";
    private const string Danger = "WGCaravanDanger";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestCaravanScratcher
  parent: MobTajaran
  components:
  - type: WGCaravanScratcher
    delay: 0.5

- type: entity
  id: WGTestCaravanSplat
  components:
  - type: WolfmedCleanable
";

    [Test]
    public async Task SixthSignFadesTheFirst()
    {
        await using var pair = await PoolManager.GetServerClient();
        var walls = await Build(pair, 7);
        var cat = await Spawn(pair, Scratcher, walls[0]);
        var entMan = pair.Server.EntMan;

        for (var i = 0; i < 6; i++)
            await Scratch(pair, cat, walls[i]);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(walls.Select(wall => entMan.HasComponent<WGScratchedSurfaceComponent>(wall)),
                Is.EqualTo(new[] { false, true, true, true, true, true, false }));

            // A surface holds one, and losing the wall makes room for another.
            Assert.That(TryScratch(entMan, cat, walls[5]), Is.False);
            entMan.DeleteEntity(walls[1]);
        });

        await Scratch(pair, cat, walls[6]);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGScratchedSurfaceComponent>(walls[2]), Is.True, "a sign faded with room to spare");
            Assert.That(entMan.HasComponent<WGScratchedSurfaceComponent>(walls[6]), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LeavingTheBodyDoesNotAddASixth()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var walls = await Build(pair, 6);
        var cat = await Spawn(pair, Scratcher, walls[0]);
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, cat));
        for (var i = 0; i < 5; i++)
            await Scratch(pair, cat, walls[i]);

        await server.WaitPost(() => Stand(entMan, cat, walls[5]));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(TryScratch(entMan, cat, walls[5]), Is.True);
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGScratchedSurfaceComponent>(walls[5]).Maker, Is.EqualTo(pair.Player!.UserId));
            Assert.That(entMan.HasComponent<WGScratchedSurfaceComponent>(walls[0]), Is.False, "the player has six signs");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AShipTakesOnlySoMany()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var ship = await Build(pair, 7);
        var station = await Build(pair, 3);
        var makers = new EntityUid[4];
        for (var i = 0; i < makers.Length; i++)
            makers[i] = await Spawn(pair, Scratcher, ship[0]);

        await pair.Server.WaitPost(() =>
            entMan.EnsureComponent<ShuttleDeedComponent>(entMan.GetComponent<TransformComponent>(ship[0]).GridUid!.Value));

        // Two each from three makers fill it. The first can't make a third even while there is room.
        await Scratch(pair, makers[0], ship[0]);
        await Scratch(pair, makers[0], ship[1]);
        await pair.Server.WaitAssertion(() =>
            Assert.That(TryScratch(entMan, makers[0], ship[2]), Is.False, "one maker has three signs on a ship"));
        for (var i = 2; i < WGCaravanSignSystem.MaxPerShip; i++)
            await Scratch(pair, makers[i / 2], ship[i]);

        await pair.Server.WaitAssertion(() =>
            Assert.That(TryScratch(entMan, makers[3], ship[6]), Is.False, "a full ship took another sign"));

        // With five signs, the first maker's oldest fades to make room on the same ship.
        foreach (var wall in station)
            await Scratch(pair, makers[0], wall);
        await Scratch(pair, makers[0], ship[6]);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGScratchedSurfaceComponent>(ship[0]), Is.False);
            Assert.That(entMan.HasComponent<WGScratchedSurfaceComponent>(ship[6]), Is.True);

            // Glass is no place for a sign.
            var window = entMan.SpawnAttachedTo("Window", entMan.GetComponent<TransformComponent>(makers[3]).Coordinates);
            Assert.That(TryScratch(entMan, makers[3], window), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlySpeakersRead()
    {
        await using var pair = await PoolManager.GetServerClient();
        var walls = await Build(pair, 3);
        var cat = await Spawn(pair, Scratcher, walls[0]);
        var human = await Spawn(pair, "MobHuman", walls[0]);
        var server = pair.Server;
        var entMan = server.EntMan;
        var signs = entMan.System<WGCaravanSignSystem>();
        var examine = entMan.System<ExamineSystemShared>();

        await server.WaitPost(() => entMan.System<MetaDataSystem>().SetEntityName(cat, "Rrakir Zahirra"));
        await Scratch(pair, cat, walls[0]);
        await server.WaitPost(() => signs.SetSigned((cat, entMan.GetComponent<WGCaravanScratcherComponent>(cat)), true));
        await Scratch(pair, cat, walls[1]);
        await server.WaitAssertion(() =>
        {
            var mask = entMan.SpawnAttachedTo("ClothingMaskGas", entMan.GetComponent<TransformComponent>(cat).Coordinates);
            Assert.That(entMan.System<InventorySystem>().TryEquip(cat, mask, "mask", silent: true, force: true), Is.True);
        });
        await Scratch(pair, cat, walls[2]);

        await server.WaitAssertion(() =>
        {
            var meaning = Loc.GetString("wg-caravan-sign-danger");
            string Read(EntityUid reader, EntityUid wall)
            {
                Stand(entMan, reader, wall);
                return examine.GetExamineText(wall, reader).ToString();
            }

            Assert.Multiple(() =>
            {
                Assert.That(Read(cat, walls[0]), Does.Contain(meaning));
                Assert.That(Read(cat, walls[0]), Does.Not.Contain("Zahirra"), "an unsigned sign names its maker");
                Assert.That(Read(cat, walls[1]), Does.Contain("Zahirra"));
                Assert.That(Read(cat, walls[1]), Does.Not.Contain("Rrakir"), "the sign gives more than the clan name");
                Assert.That(Read(cat, walls[2]), Does.Not.Contain("Zahirra"), "a masked maker signed their real name");
                Assert.That(Read(human, walls[1]), Does.Contain("scratched"));
                Assert.That(Read(human, walls[1]), Does.Not.Contain(meaning), "a human reads the sign");
                Assert.That(Read(human, walls[1]), Does.Not.Contain("Zahirra"));
                Assert.That(typeof(WGScratchSignDoAfterEvent).GetField(nameof(WGScratchSignDoAfterEvent.Sign))!.IsDefined(typeof(NonSerializedAttribute), false),
                    "every client nearby is sent the sign with the do-after");
            });

            // What a translator lends is only in the speaker's current list, and what the body knows is in the other.
            entMan.GetComponent<LanguageSpeakerComponent>(human).SpokenLanguages.Add("YaSsa");
            Assert.That(Read(human, walls[1]), Does.Not.Contain(meaning), "a translator reads the sign");
            entMan.System<LanguageSystem>().AddLanguage(human, "YaSsa");
            Assert.That(Read(human, walls[1]), Does.Contain(meaning), "a speaker of a Tajaran language can't read it");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnyoneRemovesOnceTheRestIsClean()
    {
        await using var pair = await PoolManager.GetServerClient();
        var walls = await Build(pair, 2);
        var cat = await Spawn(pair, Scratcher, walls[0]);
        var human = await Spawn(pair, "MobHuman", walls[0]);
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = entMan.System<SharedHandsSystem>();

        await Scratch(pair, cat, walls[0]);
        await Scratch(pair, cat, walls[1]);
        await server.WaitAssertion(() =>
        {
            Stand(entMan, human, walls[0]);
            var prints = entMan.EnsureComponent<ForensicsComponent>(walls[0]).Fingerprints;
            prints.Add("TEST");
            Assert.That(Click(human, "Soap", walls[0]), Is.False, "soap took the sign before the prints");
            prints.Clear();
            Assert.That(Click(human, "Soap", walls[0]), Is.True, "soap leaves the sign on a clean wall");
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGScratchedSurfaceComponent>(walls[0]), Is.False, "the soap left the sign");
            Stand(entMan, human, walls[1]);
            var splat = entMan.SpawnAttachedTo(Splat, entMan.GetComponent<TransformComponent>(walls[1]).Coordinates);
            Assert.That(Click(human, "MopItem", walls[1]), Is.False, "the mop took the sign before the splat");
            entMan.DeleteEntity(splat);
            Assert.That(Click(human, "MopItem", walls[1]), Is.True);
        });
        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
            Assert.That(entMan.HasComponent<WGScratchedSurfaceComponent>(walls[1]), Is.False, "the mop left the sign"));

        await pair.CleanReturnAsync();

        bool Click(EntityUid user, string tool, EntityUid wall)
        {
            var at = entMan.GetComponent<TransformComponent>(user).Coordinates;
            var used = entMan.SpawnAttachedTo(tool, at);
            foreach (var held in hands.EnumerateHeld(user).ToArray())
                entMan.DeleteEntity(held);
            Assert.That(hands.TryPickupAnyHand(user, used), Is.True);
            var ev = new InteractUsingEvent(user, used, wall, entMan.GetComponent<TransformComponent>(wall).Coordinates);
            entMan.EventBus.RaiseLocalEvent(wall, ev);
            return ev.Handled;
        }
    }

    /// <summary>A strip of floor with a wall on every other tile of its second row, so none stands in front of another.</summary>
    private static async Task<EntityUid[]> Build(TestPair pair, int walls)
    {
        var map = await pair.CreateTestMap();
        var entMan = pair.Server.EntMan;
        var built = Array.Empty<EntityUid>();
        await pair.Server.WaitPost(() =>
        {
            TajaranTestKit.LayFloor(entMan, pair.Server.ResolveDependency<ITileDefinitionManager>(), map.Grid, walls * 2);
            built = Enumerable.Range(0, walls)
                .Select(i => entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(map.Grid, new Vector2(i * 2 + 0.5f, 1.5f))))
                .ToArray();
        });
        await pair.RunTicksSync(5);
        return built;
    }

    private static async Task<EntityUid> Spawn(TestPair pair, string id, EntityUid wall)
    {
        var entMan = pair.Server.EntMan;
        EntityUid body = default;
        await pair.Server.WaitPost(() =>
        {
            body = entMan.SpawnAttachedTo(id, InFront(entMan, wall));
            TajaranTestKit.Protect(entMan, body);
        });
        await pair.RunTicksSync(5);
        return body;
    }

    private static EntityCoordinates InFront(IEntityManager entMan, EntityUid wall)
    {
        return entMan.GetComponent<TransformComponent>(wall).Coordinates.Offset(new Vector2(0f, -1f));
    }

    private static void Stand(IEntityManager entMan, EntityUid body, EntityUid wall)
    {
        entMan.System<SharedTransformSystem>().SetCoordinates(body, InFront(entMan, wall));
    }

    private static bool TryScratch(IEntityManager entMan, EntityUid cat, EntityUid wall)
    {
        return entMan.System<WGCaravanSignSystem>()
            .TryScratch((cat, entMan.GetComponent<WGCaravanScratcherComponent>(cat)), wall, Danger);
    }

    private static async Task Scratch(TestPair pair, EntityUid cat, EntityUid wall)
    {
        var entMan = pair.Server.EntMan;
        await pair.Server.WaitPost(() => Stand(entMan, cat, wall));
        await pair.RunTicksSync(2);
        await pair.Server.WaitAssertion(() => Assert.That(TryScratch(entMan, cat, wall), Is.True, "couldn't start a sign"));
        await pair.RunSeconds(1);
        await pair.Server.WaitAssertion(() =>
            Assert.That(entMan.HasComponent<WGScratchedSurfaceComponent>(wall), Is.True, "the sign wasn't finished"));
    }
}