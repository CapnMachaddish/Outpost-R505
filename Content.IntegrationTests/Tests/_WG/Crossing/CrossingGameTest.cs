#nullable enable
using System.Linq;
using Content.Client.UserInterface.Controls;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Shards;
using Content.IntegrationTests.Tests._WG.SideServer;
using Content.Server._WG.Crossing;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Gates;
using Content.Server._WG.SideServer;
using Content.Server._WG.Wolfden.Landings;
using Content.Server.Carrying;
using Content.Server.Database;
using Content.Shared._WG.Crossing;
using Content.Shared._WG.Shards;
using Content.Shared.Cargo.Components;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Crossing;

/// <summary>Has whoever arrives in a test come out at one place.</summary>
public sealed partial class CrossingPlaceSystem : EntitySystem
{
    public EntityCoordinates? Where;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent((ref WGCrossingArrivalEvent args) => args.Where ??= Where);
    }
}

/// <summary>A running game sends somebody to the other server on its database, and takes them back in.</summary>
[TestFixture]
public sealed class CrossingGameTest
{
    private const string Planet = "WGSurfaceMerak";

    /// <summary>Waits by the real clock, as the crossing goes by that. A fast machine gets through a thousand ticks between two looks.</summary>
    private static async Task Until(TestPair pair, Func<bool> done, string what)
    {
        for (var i = 0; i < 1200 && !done(); i++)
        {
            await pair.RunTicksSync(5);
            await Task.Delay(50);
        }

        Assert.That(done(), Is.True, what);
    }

    /// <summary>A player in a body of their own.</summary>
    private static async Task<(TestPair Pair, EntityUid Body)> Player()
    {
        var (pair, body) = await SideGameTest.Player();
        await pair.Server.WaitPost(() =>
        {
            var minds = pair.Server.System<SharedMindSystem>();
            minds.TransferTo(minds.GetOrCreateMind(pair.Player!.UserId), body, ghostCheckOverride: true, createGhost: false);
        });
        return (pair, body);
    }

    /// <summary>Opens the way, as the other server has room.</summary>
    private static async Task<WGCrossingSystem> Open(TestPair pair, SideGameTest.InRole role)
    {
        var crossing = pair.Server.System<WGCrossingSystem>();
        await role.AsOther(() => role.Db.WGSetRoom(3, 80, "ss14://example.com:1212"));
        await pair.Server.WaitPost(() =>
        {
            pair.Server.CfgMan.SetCVar(WGCrossingCVars.Enabled, true);
            crossing.AskNow();
        });
        await Until(pair, () => crossing.Open, "the other server has room");
        return crossing;
    }

    private static async Task Close(TestPair pair)
    {
        await pair.Server.WaitPost(() =>
        {
            pair.Server.CfgMan.SetCVar(WGCrossingCVars.Enabled, false);
            pair.Server.System<CrossingPlaceSystem>().Where = null;
        });
    }

    /// <summary>A backpack with these things in it, on their back.</summary>
    private static async Task<EntityUid[]> Pack(TestPair pair, EntityUid body, params string[] things)
    {
        var made = new EntityUid[things.Length];
        await pair.Server.WaitAssertion(() =>
        {
            var ents = pair.Server.EntMan;
            var at = ents.GetComponent<TransformComponent>(body).Coordinates;
            var bag = ents.SpawnAtPosition("ClothingBackpack", at);
            Assert.That(pair.Server.System<InventorySystem>().TryEquip(body, bag, "back", silent: true, force: true), Is.True);
            for (var i = 0; i < things.Length; i++)
            {
                made[i] = ents.SpawnAtPosition(things[i], at);
                Assert.That(pair.Server.System<SharedStorageSystem>().Insert(bag, made[i], out _, playSound: false), Is.True, things[i]);
            }
        });
        return made;
    }

    private static int Count(TestPair pair, string proto)
    {
        return pair.Server.EntMan.GetEntities().Count(uid => pair.Server.EntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == proto);
    }

    private static async Task<bool> Leave(TestPair pair, SideGameTest.InRole role, WGCrossingSystem crossing, EntityUid body)
    {
        var left = false;
        await role.Run(async () => left = await crossing.Leave(body, Planet));
        return left;
    }

    /// <summary>A test has no launcher that could start the game again, so a window says where to go.</summary>
    private static async Task AssertSentOn(TestPair pair)
    {
        await pair.RunTicksSync(15);
        await pair.Client.WaitAssertion(() =>
        {
            var title = pair.Client.ResolveDependency<ILocalizationManager>().GetString("wg-crossing-title");
            var windows = pair.Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<FancyWindow>().Where(window => window.Title == title).ToList();
            Assert.That(windows, Has.Count.EqualTo(1));
            windows[0].Close();
        });
    }

    /// <summary>What the game asks before it makes a new body for somebody.</summary>
    private static async Task<bool> AskToJoin(TestPair pair)
    {
        var handled = false;
        await pair.Server.WaitPost(() =>
        {
            var ev = new PlayerBeforeSpawnEvent(pair.Player!, new HumanoidCharacterProfile(), null, true, EntityUid.Invalid);
            pair.Server.EntMan.EventBus.RaiseEvent(EventSource.Local, ev);
            handled = ev.Handled;
        });
        return handled;
    }

    /// <summary>They leave, never get over and are back with what they took along.</summary>
    [Test]
    public async Task WhoeverTurnsRoundHasWhatTheyTook()
    {
        var (pair, body) = await Player();
        await using (var role = await SideGameTest.InRole.Begin(pair, WGSideRole.Side))
        {
            var ents = pair.Server.EntMan;
            var crossing = await Open(pair, role);
            var things = await Pack(pair, body, "Wrench", "SpaceCash100");
            Assert.That(await Leave(pair, role, crossing, body), Is.True);
            await AssertSentOn(pair);
            Assert.That(ents.Deleted(body), Is.True, "nothing of them stays");
            Assert.That(Count(pair, "Wrench"), Is.Zero);
            Assert.That(ents.EntityExists(things[1]) && ents.HasComponent<CashComponent>(things[1]), Is.True, "cash stays");

            WolfgateCrossing? found = null;
            await role.AsOther(async () => found = await role.Db.WGFindArrival(pair.Player!.UserId));
            Assert.That((found?.Planet, found?.Data.Length > 1000), Is.EqualTo((Planet, true)));

            // Until they ask, nothing pulls them back.
            var place = await pair.CreateTestMap();
            await pair.Server.WaitPost(() => pair.Server.System<CrossingPlaceSystem>().Where = place.GridCoords);
            await pair.RunTicksSync(60);
            Assert.That(Count(pair, "Wrench"), Is.Zero);

            Assert.That(await AskToJoin(pair), Is.True, "no new body");
            await Until(pair, () => pair.Player!.AttachedEntity is { } back && ents.EntityExists(back) && Count(pair, "Wrench") == 1, "they are back");
            await pair.Server.WaitAssertion(() => Assert.That(ents.GetComponent<TransformComponent>(pair.Player!.AttachedEntity!.Value).MapUid, Is.EqualTo(place.MapUid)));
            await role.AsOther(async () => Assert.That(await role.Db.WGFindArrival(pair.Player!.UserId), Is.Null, "and nobody waits for them over there"));
            Assert.That(await AskToJoin(pair), Is.False);
            await Close(pair);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>An arch in the wild leads to Wolfgate while there is room, and into the wild while there is none.</summary>
    [Test]
    public async Task AnArchLeadsToWolfgateWhileThereIsRoom()
    {
        var (pair, body) = await Player();
        await using (var role = await SideGameTest.InRole.Begin(pair, WGSideRole.Side))
        {
            var server = pair.Server;
            var ents = server.EntMan;
            var shards = server.System<WGShardSystem>();
            var away = server.System<WGDenAwaySystem>();
            await server.WaitPost(() =>
            {
                var cfg = server.CfgMan;
                ShardLoadTest.NoLimits(cfg);
                cfg.SetCVar(WGShardCVars.PracticeTrips, 0);
                cfg.SetCVar(WGShardCVars.SliceMs, 50f);
                cfg.SetCVar(WGShardCVars.HalfSize, 32);
                cfg.SetCVar(WGShardCVars.EmptySeconds, 100000f);
                cfg.SetCVar(WGShardCVars.BlinkMinutes, 0f);
                cfg.SetCVar(WGShardCVars.Enabled, true);
            });
            await Until(pair, () => shards is { Listed: true, Ready: true }, "zones can be made");
            var crossing = await Open(pair, role);

            var number = Enumerable.Range(1, 1000).First(seed => WGDenAwaySystem.LeadsAway(seed, 0, 0));
            WGShard zone = default!;
            await server.WaitPost(() => zone = shards.Create("WGShardWildMerak", number));
            await Until(pair, () => shards.IsOpen(zone), "the zone is there");
            EntityUid arch = default;
            WGGateComponent gate = default!;
            void Stand(float inward) => server.System<SharedTransformSystem>().SetCoordinates(body, new EntityCoordinates(zone.Map!.Value, ents.GetComponent<TransformComponent>(arch).LocalPosition * inward));
            await server.WaitAssertion(() =>
            {
                var gates = ents.AllEntityQueryEnumerator<WGGateComponent, TransformComponent>();
                while (gates.MoveNext(out var uid, out var comp, out var xform))
                {
                    if (xform.MapUid == zone.Map && comp is { Index: 0, Marked: false })
                        (arch, gate) = (uid, comp);
                }

                Assert.That(arch.IsValid(), Is.True);
                Assert.That(away.LandingBehind(zone, 0)?.Planet.Id, Is.EqualTo(Planet));
                Stand(0.8f);
            });
            await Until(pair, () => gate.State == WGGateState.Away, "it leads to Wolfgate");

            await role.AsOther(() => role.Db.WGSetRoom(80, 80, "ss14://example.com:1212"));
            await server.WaitPost(crossing.AskNow);
            await Until(pair, () => gate.State is WGGateState.Stirring or WGGateState.Open, "Wolfgate is full, so it leads into the wild");
            await role.AsOther(() => role.Db.WGSetRoom(3, 80, "ss14://example.com:1212"));
            await server.WaitPost(crossing.AskNow);
            await Until(pair, () => gate.State == WGGateState.Away, "there is room again");

            await server.WaitPost(() => Stand(1f));
            await Until(pair, () => away.QuestionFor(pair.Player!.UserId) != null, "they are asked");
            await pair.RunTicksSync(30);
            Assert.That(ents.GetComponent<TransformComponent>(body).MapUid, Is.EqualTo(zone.Map), "nobody goes unasked");
            await server.WaitPost(() => away.QuestionFor(pair.Player!.UserId)!.HandleMessage(new WGCrossingAskMessage(true)));
            await Until(pair, () => ents.Deleted(body), "they have left");
            await AssertSentOn(pair);
            await role.AsOther(async () => Assert.That((await role.Db.WGFindArrival(pair.Player!.UserId))?.Planet, Is.EqualTo(Planet)));

            await Close(pair);
            await server.WaitPost(() => shards.Shards.ToList().ForEach(shards.Delete));
            await Until(pair, () => shards.Shards.Count == 0, "the zones are deleted");
            await server.WaitPost(() => server.CfgMan.SetCVar(WGShardCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>An arch on a planet of Wolfgate says what has to stay, and whoever comes from Wolfden comes out beside it.</summary>
    [Test]
    public async Task AnArchOnAPlanetLeadsToWolfden()
    {
        var (pair, body) = await Player();
        await using (var role = await SideGameTest.InRole.Begin(pair, WGSideRole.Main))
        {
            var server = pair.Server;
            var ents = server.EntMan;
            var arches = server.System<WGCrossingArchSystem>();
            var maps = server.System<SharedMapSystem>();
            var transform = server.System<SharedTransformSystem>();
            var user = pair.Player!.UserId;
            var field = await pair.CreateTestMap();
            EntityUid arch = default;
            await server.WaitPost(() =>
            {
                var floor = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
                for (var x = -6; x <= 6; x++)
                for (var y = -6; y <= 6; y++)
                {
                    maps.SetTile(field.Grid, new Vector2i(x, y), floor);
                }

                arch = arches.Make(new EntityCoordinates(field.Grid, 0.5f, 0.5f), Planet);
            });
            var things = await Pack(pair, body, "Wrench", "PassengerPDA");
            await server.WaitPost(() => transform.SetCoordinates(body, new EntityCoordinates(field.Grid, 0.5f, 0.5f)));
            await pair.RunTicksSync(60);
            Assert.That(arches.QuestionFor(user), Is.Null, "it is dark while the way is closed");

            await Open(pair, role);
            await Until(pair, () => arches.QuestionFor(user) != null, "they are asked");
            var said = (WGCrossingAskEuiState) arches.QuestionFor(user)!.GetNewState();
            Assert.That(said.Text, Does.Contain(ents.GetComponent<MetaDataComponent>(things[1]).EntityName).And.Not.Contain(ents.GetComponent<MetaDataComponent>(things[0]).EntityName));
            await server.WaitPost(() => arches.QuestionFor(user)!.HandleMessage(new WGCrossingAskMessage(false)));
            await pair.RunTicksSync(60);
            Assert.That(arches.QuestionFor(user), Is.Null, "a no counts until they have walked off");

            await server.WaitPost(() => transform.SetCoordinates(body, new EntityCoordinates(field.Grid, 5.5f, 5.5f)));
            await pair.RunTicksSync(30);
            await server.WaitPost(() => transform.SetCoordinates(body, new EntityCoordinates(field.Grid, 0.5f, 0.5f)));
            await Until(pair, () => arches.QuestionFor(user) != null, "they are asked again");
            await server.WaitPost(() => arches.QuestionFor(user)!.HandleMessage(new WGCrossingAskMessage(true)));
            await Until(pair, () => ents.Deleted(body), "they have left");
            await AssertSentOn(pair);
            await server.WaitAssertion(() =>
            {
                Assert.That(ents.GetComponent<TransformComponent>(things[1]).ParentUid, Is.EqualTo(field.Grid.Owner), "it lies on the ground");
                var ev = new WGCrossingArrivalEvent(pair.Player!, Planet, false, default);
                ents.EventBus.RaiseEvent(EventSource.Local, ref ev);
                Assert.That(ev.Where, Is.Not.Null);
                var far = (transform.ToMapCoordinates(ev.Where!.Value).Position - transform.GetWorldPosition(arch)).Length();
                Assert.That(far, Is.InRange(1.5f, 4f), "beside the arch and not in it");
            });
            await role.AsOther(async () => Assert.That((await role.Db.WGFindArrival(user))?.Planet, Is.EqualTo(Planet)));
            await Close(pair);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>They are on the other server by the time this one unpacks them.</summary>
    [Test]
    public async Task NobodyIsOnBothServers()
    {
        var (pair, body) = await Player();
        await using (var role = await SideGameTest.InRole.Begin(pair, WGSideRole.Side))
        {
            var crossing = await Open(pair, role);
            await Pack(pair, body, "Wrench");
            Assert.That(await Leave(pair, role, crossing, body), Is.True);
            await AssertSentOn(pair);
            await role.AsOther(async () =>
            {
                var found = await role.Db.WGFindArrival(pair.Player!.UserId);
                Assert.That(await role.Db.WGArrive(found!.Id, settled: true), Is.True);
            });

            var place = await pair.CreateTestMap();
            await pair.Server.WaitPost(() => pair.Server.System<CrossingPlaceSystem>().Where = place.GridCoords);
            Assert.That(await AskToJoin(pair), Is.True);

            // It looks for them by the real clock, which is slower than the test's.
            var waits = true;
            for (var i = 0; i < 200 && waits; i++)
            {
                await pair.RunTicksSync(5);
                await Task.Delay(50);
                waits = await AskToJoin(pair);
            }

            Assert.That(waits, Is.False, "they can play here with a new body");
            await pair.RunTicksSync(5);
            Assert.That((Count(pair, "Wrench"), pair.Player!.AttachedEntity), Is.EqualTo((0, (EntityUid?) null)));
            await Close(pair);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A deposit box decides what goes to Wolfden, and nobody gets there while it is full.</summary>
    [Test]
    public async Task WhatABoxRefusesStaysOnWolfgate()
    {
        var (pair, body) = await Player();
        await using (var role = await SideGameTest.InRole.Begin(pair, WGSideRole.Main))
        {
            var crossing = await Open(pair, role);
            var things = await Pack(pair, body, "Wrench", "PassengerPDA", "SpaceCash100", "FoodBreadPlain");
            await pair.Server.WaitAssertion(() =>
            {
                Assert.That(crossing.StaysBehind(body), Is.EquivalentTo(new[] { things[1], things[2] }));
                Assert.That(Count(pair, "SafetyDepositBoxLarge"), Is.Zero, "the box was only asked");
                Assert.That(crossing.WhyNot(body), Is.Null);
                var minds = pair.Server.System<SharedMindSystem>();
                var mind = minds.GetMind(pair.Player!.UserId)!.Value;
                var borrowed = pair.Server.EntMan.SpawnAtPosition("MobHuman", pair.Server.EntMan.GetComponent<TransformComponent>(body).Coordinates);
                minds.Visit(mind, borrowed);
                Assert.That(crossing.WhyNot(borrowed), Is.Not.Null, "a body they only visit stays");
                minds.UnVisit(mind);

                // Somebody on their shoulders would be packed along.
                var transform = pair.Server.System<SharedTransformSystem>();
                transform.SetCoordinates(borrowed, new EntityCoordinates(body, default));
                Assert.That(crossing.WhyNot(body)?.Id, Is.EqualTo("wg-crossing-no-carrying"));
                transform.SetCoordinates(borrowed, pair.Server.EntMan.GetComponent<TransformComponent>(body).Coordinates);
                Assert.That(crossing.WhyNot(body), Is.Null);
            });

            // They pick another player up and try to go. Both stay, and the other one is still on their shoulder.
            EntityUid other = default;
            var ents = pair.Server.EntMan;
            await pair.Server.WaitAssertion(() =>
            {
                other = ents.SpawnAtPosition("MobMonkey", ents.GetComponent<TransformComponent>(body).Coordinates);
                var minds = pair.Server.System<SharedMindSystem>();
                minds.TransferTo(minds.CreateMind(null), other, createGhost: false);
                Assert.That(pair.Server.System<CarryingSystem>().TryCarry(body, other), Is.True);
            });
            Assert.That(await Leave(pair, role, crossing, body), Is.False);
            await pair.Server.WaitAssertion(() =>
            {
                Assert.That(ents.EntityExists(body) && ents.EntityExists(other), Is.True);
                Assert.That(ents.GetComponent<TransformComponent>(other).ParentUid, Is.EqualTo(body));
                pair.Server.System<CarryingSystem>().DropCarried(body, other);
                Assert.That(crossing.WhyNot(body), Is.Null, "with their hands free they can go");
            });

            await role.AsOther(() => role.Db.WGSetRoom(80, 80, "ss14://example.com:1212"));
            await pair.Server.WaitPost(crossing.AskNow);
            await Until(pair, () => !crossing.Open, "it is full");
            Assert.That(await Leave(pair, role, crossing, body), Is.False);
            Assert.That(pair.Player!.AttachedEntity, Is.EqualTo((EntityUid?) body));
            await Close(pair);
        }

        await pair.CleanReturnAsync();
    }
}
