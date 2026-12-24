#nullable enable
using System.Linq;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceHarpy.Lullaby;
using Content.Server.Instruments;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Instruments;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.RaceHarpy;

/// <summary>A lullaby needs a song, a listener who lies down and a yes. It dulls pain while it lasts, and a hit ends it and wakes the sleeper.</summary>
[TestFixture]
[TestOf(typeof(WGLullabySystem))]
public sealed class LullabyTest
{
    private const string Quick = "WGTestHarpyQuickSinger";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHarpy
  id: WGTestHarpyQuickSinger
  components:
  - type: WGLullabySinger
    sleepAfter: 1
";

    [Test]
    public async Task SoothesWhoeverAgreed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var lullaby = entMan.System<WGLullabySystem>();
        var ask = entMan.System<WGPlayerAskSystem>();
        var pain = entMan.System<PainSystem>();
        var standing = entMan.System<StandingStateSystem>();

        EntityUid harpy = default, human = default;
        await server.WaitAssertion(() =>
        {
            HarpyTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, HarpyTestKit.IndoorTile);
            harpy = HarpyTestKit.PlaceBody(entMan, grid, Quick, 1, 1);
            human = HarpyTestKit.PlaceBody(entMan, grid, "MobHuman", 2, 1);
            var torso = entMan.System<SharedBodySystem>().GetBodyChildrenOfType(human, BodyPartType.Torso).First().Id;
            Assert.That(pain.SetPain(torso, 40), Is.True);

            standing.Down(human);
            Assert.That(lullaby.TryOffer(Singer(), human), Is.False, "it sings without a song");
            SetPlaying(entMan, harpy, true);
            standing.Stand(human, force: true);
            Assert.That(lullaby.TryOffer(Singer(), human), Is.False, "it sang to someone on their feet");

            standing.Down(human);
            Assert.That(lullaby.TryOffer(Singer(), human), Is.True);
            Assert.That(Singer().Comp.Listener, Is.Null, "it sang before they said yes");
            Assert.That(ask.TryAccept(human, Singer().Comp.AskAlert), Is.True);
            Assert.That(Singer().Comp.Listener, Is.EqualTo(human));
            Assert.That(Felt(), Is.EqualTo(0.8f).Within(0.05f), "the song took away too much or too little");
            Assert.That(lullaby.TrySleep((human, entMan.GetComponent<WGLulledComponent>(human))), Is.False, "it knocked them out at once");
        });
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(Singer().Comp.Listener, Is.EqualTo(human), "the song broke off by itself");
            Assert.That(Felt(), Is.EqualTo(0.8f).Within(0.1f), "the relief adds up");
            Assert.That(entMan.HasComponent<SleepingComponent>(human), Is.False, "it sent them to sleep unasked");
            Assert.That(lullaby.TrySleep((human, entMan.GetComponent<WGLulledComponent>(human))), Is.True);
            Assert.That(entMan.HasComponent<SleepingComponent>(human), Is.True);

            var hit = new WolfmedBodyHitEvent(1);
            entMan.EventBus.RaiseLocalEvent(human, ref hit);
            Assert.That(entMan.HasComponent<SleepingComponent>(human), Is.False, "they slept through a hit");
            Assert.That(Singer().Comp.Listener, Is.Null, "the song went on after a hit");
            Assert.That(Felt(), Is.EqualTo(1f).Within(0.01f), "the pain stayed away after the song");
        });

        await pair.CleanReturnAsync();

        Entity<WGLullabySingerComponent> Singer() => (harpy, entMan.GetComponent<WGLullabySingerComponent>(harpy));

        // The share of their pain the listener feels.
        float Felt() => pain.GetPain(human).Float() / pain.GetRawPain(human).Float();
    }

    [Test]
    public async Task EndsWithTheSongOrBusyHands()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var lullaby = entMan.System<WGLullabySystem>();
        var hands = entMan.System<SharedHandsSystem>();

        EntityUid harpy = default, human = default, mug = default;
        await server.WaitAssertion(() =>
        {
            HarpyTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, HarpyTestKit.IndoorTile);
            harpy = HarpyTestKit.PlaceBody(entMan, grid, Quick, 1, 1);
            human = HarpyTestKit.PlaceBody(entMan, grid, "MobHuman", 2, 1);
            mug = HarpyTestKit.Place(entMan, grid, "DrinkMug", 1, 1);
            entMan.System<StandingStateSystem>().Down(human);
            SetPlaying(entMan, harpy, true);

            Begin();
            SetPlaying(entMan, harpy, false);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(Singer().Comp.Listener, Is.Null, "the lullaby outlived the song");
            SetPlaying(entMan, harpy, true);
            Begin();
            Assert.That(hands.TryPickupAnyHand(harpy, mug), Is.True);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(Singer().Comp.Listener, Is.Null, "it sang on with its hands full");
            Assert.That(lullaby.TryOffer(Singer(), human), Is.False);
        });

        await pair.CleanReturnAsync();

        Entity<WGLullabySingerComponent> Singer() => (harpy, entMan.GetComponent<WGLullabySingerComponent>(harpy));

        void Begin()
        {
            Assert.That(lullaby.TryOffer(Singer(), human), Is.True);
            Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(human, Singer().Comp.AskAlert), Is.True);
            Assert.That(Singer().Comp.Listener, Is.EqualTo(human));
        }
    }

    [Test]
    public async Task EndsWithoutEitherOfThem()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var lullaby = entMan.System<WGLullabySystem>();

        EntityUid harpy = default, human = default;
        await server.WaitAssertion(() =>
        {
            HarpyTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, HarpyTestKit.IndoorTile);
            harpy = HarpyTestKit.PlaceBody(entMan, grid, Quick, 1, 1);
            human = HarpyTestKit.PlaceBody(entMan, grid, "MobHuman", 2, 1);
            entMan.System<StandingStateSystem>().Down(human);
            SetPlaying(entMan, harpy, true);

            server.PlayerMan.SetAttachedEntity(pair.Player!, human);
            Begin();
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            Assert.That(entMan.GetComponent<WGLullabySingerComponent>(harpy).Listener, Is.Null, "it sings to someone who left");
            Assert.That(entMan.HasComponent<WGLulledComponent>(human), Is.False);

            server.PlayerMan.SetAttachedEntity(pair.Player!, harpy);
            Begin();
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            Assert.That(entMan.HasComponent<WGLulledComponent>(human), Is.False, "a singer who left sings on");

            Begin();
            entMan.DeleteEntity(harpy);
            Assert.That(entMan.HasComponent<WGLulledComponent>(human), Is.False, "the song outlived the singer");
        });

        await pair.CleanReturnAsync();

        void Begin()
        {
            Entity<WGLullabySingerComponent> singer = (harpy, entMan.GetComponent<WGLullabySingerComponent>(harpy));
            Assert.That(lullaby.TryOffer(singer, human), Is.True);
            Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(human, singer.Comp.AskAlert), Is.True);
            Assert.That(entMan.HasComponent<WGLulledComponent>(human), Is.True);
        }
    }

    /// <summary>Only the instrument window of a connected player starts a song, so the test says there is one.</summary>
    private static void SetPlaying(IEntityManager entMan, EntityUid harpy, bool playing)
    {
        typeof(SharedInstrumentComponent).GetProperty(nameof(SharedInstrumentComponent.Playing))!
            .SetValue(entMan.GetComponent<InstrumentComponent>(harpy), playing);
    }
}