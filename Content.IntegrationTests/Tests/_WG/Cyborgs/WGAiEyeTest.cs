#nullable enable
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cyborgs;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Holopad;
using Content.Shared.Movement.Components;
using Content.Shared.Power;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>An AI core gets a new eye when its own is deleted, hears about its eye again after a long camera feed, reaches linked borgs across a planet's layers and changes its hologram.</summary>
[TestFixture]
[TestOf(typeof(WGAiEyeSystem))]
public sealed class WGAiEyeTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGAiEyeTestBorg
  components:
  - type: MindContainer
  - type: MobState
  - type: Actions
  - type: AiRemoteController
";

    [Test]
    public async Task DeletedEyeIsReplacedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid core = default;
        EntityUid brain = default;
        EntityUid eye = default;
        await server.WaitAssertion(() =>
        {
            (core, brain) = SpawnAi(entMan, map.GridCoords);
            eye = entMan.GetComponent<StationAiCoreComponent>(core).RemoteEntity!.Value;
            Assert.That(entMan.GetComponent<WGAiEyeComponent>(eye).Core, Is.EqualTo(core));

            entMan.DeleteEntity(eye);
            Assert.That(entMan.GetComponent<StationAiCoreComponent>(core).RemoteEntity, Is.Null,
                "The core still points at its deleted eye.");
        });
        // A new core has no power, and so gets no eye, until the next power update.
        await PoolManager.WaitUntil(server, () => entMan.GetComponent<StationAiCoreComponent>(core).RemoteEntity != null, maxTicks: 300);
        await server.WaitAssertion(() =>
        {
            var found = entMan.GetComponent<StationAiCoreComponent>(core).RemoteEntity;
            Assert.That(found, Is.Not.Null, "The core never got a new eye.");
            Assert.That(found, Is.Not.EqualTo(eye));
            Assert.That(entMan.GetComponent<EyeComponent>(brain).Target, Is.EqualTo(found), "The AI doesn't look through its new eye.");
            Assert.That(entMan.GetComponent<RelayInputMoverComponent>(brain).RelayEntity, Is.EqualTo(found), "The AI doesn't move its new eye.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A core that loses power right after its eye was deleted gets no new eye until the power is back.</summary>
    [Test]
    public async Task DeletedEyeWaitsForPowerTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var power = server.System<PowerReceiverSystem>();
        var map = await pair.CreateTestMap();

        EntityUid core = default;
        await server.WaitPost(() => (core, _) = SpawnAi(entMan, map.GridCoords));
        await PoolManager.WaitUntil(server, () => entMan.GetComponent<StationAiCoreComponent>(core).RemoteEntity != null, maxTicks: 300);
        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(entMan.GetComponent<StationAiCoreComponent>(core).RemoteEntity);

            // The power goes before the next update, whichever system updates first.
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(core);
            power.SetPowerDisabled(core, true, receiver);
            receiver.Powered = false;
            var ev = new PowerChangedEvent(false, 0f);
            entMan.EventBus.RaiseLocalEvent(core, ref ev);
        });
        await server.WaitRunTicks(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<StationAiCoreComponent>(core).RemoteEntity, Is.Null, "A core without power got a new eye.");
            power.SetPowerDisabled(core, false);
        });
        // The power is only back at the next power update, and those come every half second.
        await PoolManager.WaitUntil(server, () => entMan.GetComponent<StationAiCoreComponent>(core).RemoteEntity != null, maxTicks: 300);
        await server.WaitAssertion(() => Assert.That(entMan.GetComponent<StationAiCoreComponent>(core).RemoteEntity, Is.Not.Null,
            "The core has no eye although its power is back."));

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A client that dropped the eye during a feed only predicts it again if the relay naming it is sent with it. The
    /// server used to send the eye alone.
    /// </summary>
    [Test]
    public async Task ReturningToEyeResendsRelayTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid brain = default;
        EntityUid eye = default;
        EntityUid elsewhere = default;
        await server.WaitPost(() =>
        {
            (var core, brain) = SpawnAi(entMan, map.GridCoords);
            eye = entMan.GetComponent<StationAiCoreComponent>(core).RemoteEntity!.Value;
            elsewhere = entMan.SpawnAttachedTo(null, map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);
            entMan.System<SharedEyeSystem>().SetTarget(brain, elsewhere);
        });
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            var relay = entMan.GetComponent<RelayInputMoverComponent>(brain);
            var before = relay.LastModifiedTick;
            entMan.System<SharedEyeSystem>().SetTarget(brain, eye);
            Assert.That(relay.RelayEntity, Is.EqualTo(eye));
            Assert.That(relay.LastModifiedTick, Is.GreaterThan(before), "The relay isn't sent again as the AI returns to its eye.");
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A linked borg stays in reach between a planet's layers, but not on a map that is no part of the sector.</summary>
    [Test]
    public async Task LinkedBorgAcrossPlanetLayersTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        await PlanetFixture.EnableFeature(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var layers = await PlanetFixture.BuildStandalone(pair);
        await PlanetFixture.LayTiles(pair, layers[0], new Vector2i(-2, -2), new Vector2i(4, 4));
        var elsewhere = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var links = entMan.System<WGAiRemoteLinkSystem>();
            var (_, brain) = SpawnAi(entMan, new EntityCoordinates(layers[0], new Vector2(0.5f, 0.5f)));
            var above = entMan.SpawnAttachedTo("WGAiEyeTestBorg", new EntityCoordinates(layers[^1], new Vector2(0.5f, 0.5f)));
            var away = entMan.SpawnAttachedTo("WGAiEyeTestBorg", elsewhere.GridCoords);

            Assert.That(links.CanReach(brain, above), Is.False, "A borg the AI never controlled is in reach.");
            links.Link(brain, above);
            links.Link(brain, away);
            Assert.That(links.CanReach(brain, above), Is.True, "A linked borg on another layer of the same planet is out of reach.");
            Assert.That(links.CanReach(brain, away), Is.False, "A linked borg on a private map is in reach.");
        });

        await PlanetFixture.Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HologramFiguresTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var holograms = entMan.System<WGAiHologramSystem>();
            var (_, brain) = SpawnAi(entMan, map.GridCoords);
            var avatar = entMan.GetComponent<HolographicAvatarComponent>(brain);
            foreach (var figure in WGAiHologramSystem.Figures)
            {
                Assert.That(holograms.SetFigure(brain, figure), Is.True, $"{figure} has no hologram.");
                Assert.That(avatar.LayerData, Is.Not.Empty);
            }

            Assert.That(avatar.LayerData[0].State, Is.EqualTo("alive"));
            Assert.That(holograms.SetFigure(brain, "MobHuman"), Is.False, "An AI took a figure that isn't on offer.");
            Assert.That(avatar.LayerData[0].State, Is.EqualTo("alive"));
        });

        await pair.CleanReturnAsync();
    }

    private static (EntityUid Core, EntityUid Brain) SpawnAi(IEntityManager entMan, EntityCoordinates coords)
    {
        var core = entMan.SpawnAttachedTo("PlayerStationAiVessel", coords);
        Assert.That(entMan.System<SharedStationAiSystem>().TryGetHeld(new Entity<StationAiCoreComponent?>(core, null), out var brain),
            "The core spawned empty.");
        return (core, brain);
    }
}
