#nullable enable
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Cooking;
using Content.Server._WG.RaceMoth;
using Content.Server.Light.EntitySystems;
using Content.Server.Mind;
using Content.Shared._WG.RaceMoth;
using Content.Shared.Buckle;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Light.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceMoth;

/// <summary>
/// A moth has one lamp of its own for twenty minutes, in its color and under its name. Sitting by it while it is on gives
/// comfort to its keeper and to whoever sits with them, and to nobody else.
/// </summary>
[TestFixture]
[TestOf(typeof(WGOwnLampSystem))]
public sealed class OwnLampTest
{
    private static readonly Color First = WGOwnLampSystem.Colors[0].Color;
    private static readonly Color Second = WGOwnLampSystem.Colors[^1].Color;

    [Test]
    public async Task OneLampInItsKeepersColor()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var own = entMan.System<WGOwnLampSystem>();
        var map = await pair.CreateTestMap();
        var floor = await LayDeck(pair, map.Grid);
        EntityUid moth = default, other = default, lamp = default, spare = default;

        await server.WaitPost(() =>
        {
            moth = Spawn(entMan, "MobMoth", floor);
            other = Spawn(entMan, "MobMoth", floor);
            lamp = entMan.SpawnAttachedTo("Lantern", floor);
            spare = entMan.SpawnAttachedTo("Lantern", floor);
            server.PlayerMan.SetAttachedEntity(pair.Player!, moth);
        });
        var rival = (await server.AddDummySessions(1))[0];
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(rival, other));
        await pair.RunTicksSync(10);

        Color Shown(EntityUid uid)
        {
            Assert.That(client.System<SharedPointLightSystem>().TryGetLight(pair.ToClientUid(uid), out var light), Is.True);
            return light!.Color;
        }

        var plain = Color.White;
        await client.WaitPost(() => plain = Shown(spare));
        await server.WaitAssertion(() =>
        {
            Assert.That(own.TryPick(Keeper(entMan, moth), lamp, First), Is.True);
            Assert.That(own.TryPick(Keeper(entMan, other), lamp, Second), Is.False, "someone took a lamp that has a keeper");
            Assert.That(own.TryPick(Keeper(entMan, moth), spare, First), Is.False, "a second lamp in twenty minutes");
            Assert.That(own.TryPick(Keeper(entMan, moth), entMan.SpawnAttachedTo("ClothingHeadHatHardhatBlue", floor), First), Is.False, "a hardhat is no lamp");

            var text = entMan.System<ExamineSystemShared>().GetExamineText(lamp, other).ToString();
            Assert.That(text, Does.Contain(entMan.GetComponent<MetaDataComponent>(moth).EntityName), "the lamp doesn't say whose it is");
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(Shown(lamp), Is.EqualTo(First), "the client shows the old color"));

        // Another color is free, and a lamp that is nobody's again has its own back.
        await server.WaitAssertion(() => Assert.That(own.TryPick(Keeper(entMan, moth), lamp, Second), Is.True, "a new color cost a new wait"));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(Shown(lamp), Is.EqualTo(Second)));
        await server.WaitPost(() => entMan.RemoveComponent<WGOwnLampComponent>(lamp));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(Shown(lamp), Is.EqualTo(plain), "the lamp kept its keeper's color"));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ComfortsThoseSeatedByIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var floor = await LayDeck(pair, map.Grid);
        EntityUid moth = default, guest = default, standing = default, far = default, lamp = default;

        await server.WaitPost(() =>
        {
            moth = Spawn(entMan, "MobMoth", floor);
            guest = Spawn(entMan, "MobHuman", floor.Offset(new Vector2(2f, 0f)));
            standing = Spawn(entMan, "MobHuman", floor.Offset(new Vector2(1f, 1f)));
            far = Spawn(entMan, "MobHuman", floor.Offset(new Vector2(6f, 0f)));
            lamp = entMan.SpawnAttachedTo("Lantern", floor.Offset(new Vector2(1f, 0f)));
            server.PlayerMan.SetAttachedEntity(pair.Player!, moth);
        });

        // Comfort is for players.
        var others = await server.AddDummySessions(3);
        await server.WaitPost(() =>
        {
            server.PlayerMan.SetAttachedEntity(others[0], guest);
            server.PlayerMan.SetAttachedEntity(others[1], standing);
            server.PlayerMan.SetAttachedEntity(others[2], far);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var buckles = entMan.System<SharedBuckleSystem>();
            foreach (var sitter in new[] { moth, guest, far })
            {
                var chair = entMan.SpawnAttachedTo("Chair", entMan.GetComponent<TransformComponent>(sitter).Coordinates);
                Assert.That(buckles.TryBuckle(sitter, sitter, chair, popup: false), Is.True, "Precondition: nobody can sit.");
            }

            Assert.That(entMan.System<WGOwnLampSystem>().TryPick(Keeper(entMan, moth), lamp, First), Is.True);
        });

        // A lamp that is off comforts nobody.
        await pair.RunSeconds(6);
        await server.WaitAssertion(() =>
        {
            Assert.That(Comfort(entMan, moth), Is.Zero, "a dark lamp is a comfort");
            var lights = entMan.System<HandheldLightSystem>();
            Assert.That(lights.TurnOn(moth, (lamp, entMan.GetComponent<HandheldLightComponent>(lamp))), Is.True);
        });

        await pair.RunSeconds(11);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Comfort(entMan, moth), Is.GreaterThan(0f), "its keeper gets nothing from the lamp");
                Assert.That(Comfort(entMan, guest), Is.GreaterThan(0f), "whoever sits with them gets nothing");
                Assert.That(Comfort(entMan, standing), Is.Zero, "standing by it was enough");
                Assert.That(Comfort(entMan, far), Is.Zero, "it reached across the room");
            });

            // Never past what a hearth gives.
            var meals = entMan.System<WGMealSystem>();
            for (var i = 0; i < 100; i++)
                meals.SitByLamp(moth);
            Assert.That(Comfort(entMan, moth), Is.EqualTo(60f).Within(0.01f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OutlivesItsKeeperOnlyUntilSomeoneClearsIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var own = entMan.System<WGOwnLampSystem>();
        var map = await pair.CreateTestMap();
        var floor = await LayDeck(pair, map.Grid);
        EntityUid moth = default, human = default, lamp = default;
        var player = (await server.AddDummySessions(1))[0];

        await server.WaitPost(() =>
        {
            moth = Spawn(entMan, "MobMoth", floor);
            human = Spawn(entMan, "MobHuman", floor);
            lamp = entMan.SpawnAttachedTo("Lantern", floor);
            var minds = entMan.System<MindSystem>();
            var mind = minds.CreateMind(player.UserId);
            minds.TransferTo(mind, moth, mind: mind.Comp);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(human, lamp), Is.True, "Precondition: nobody holds the lamp.");
            Assert.That(own.TryPick(Keeper(entMan, moth), lamp, First), Is.False, "claimed a lamp out of someone else's hand");
            Assert.That(hands.TryDrop(human, lamp), Is.True);
            Assert.That(own.TryPick(Keeper(entMan, moth), lamp, First), Is.True);

            Assert.That(own.TryClear(human, lamp), Is.False, "cleared a living keeper's lamp");
            entMan.System<MobStateSystem>().ChangeMobState(moth, MobState.Dead);
            Assert.That(own.TryClear(human, lamp), Is.True, "a dead keeper held on to the lamp");
            Assert.That(entMan.HasComponent<WGOwnLampComponent>(lamp), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    private static float Comfort(IEntityManager entMan, EntityUid uid)
    {
        return entMan.TryGetComponent<WGComfortComponent>(uid, out var comfort) ? comfort.Comfort : 0f;
    }

    private static Entity<WGLampKeeperComponent> Keeper(IEntityManager entMan, EntityUid uid)
    {
        return (uid, entMan.GetComponent<WGLampKeeperComponent>(uid));
    }

    private static EntityUid Spawn(IEntityManager entMan, string id, EntityCoordinates at)
    {
        var body = entMan.SpawnAttachedTo(id, at);
        MothTestKit.Protect(entMan, body);
        return body;
    }

    private static async Task<EntityCoordinates> LayDeck(TestPair pair, Entity<MapGridComponent> grid)
    {
        await pair.Server.WaitPost(() =>
            MothTestKit.LayDeck(pair.Server.EntMan, pair.Server.ResolveDependency<ITileDefinitionManager>(), grid, 12));
        return new EntityCoordinates(grid, new Vector2(1.5f, 1.5f));
    }
}
