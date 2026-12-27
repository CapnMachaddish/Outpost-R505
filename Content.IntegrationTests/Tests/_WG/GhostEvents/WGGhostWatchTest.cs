#nullable enable
using Content.Client._WG.Ghost;
using Content.Client._WG.GhostEvents;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.GhostEvents;
using Content.Server.Polymorph.Systems;
using Content.Shared._WG.GhostEvents;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared.Mind;
using Content.Shared.Players;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using WGGhostWatchSystem = Content.Client._WG.GhostEvents.WGGhostWatchSystem;

namespace Content.IntegrationTests.Tests._WG.GhostEvents;

/// <summary>The auto-observer goes where something is happening, and leaves the ghost alone once the player does anything.</summary>
[TestOf(typeof(WGGhostWatchSystem))]
public sealed class WGGhostWatchTest : InteractionTest
{
    [Test]
    public async Task ItGoesToAnEventAndStopsWhenThePlayerActs()
    {
        var watch = CEntMan.System<WGGhostWatchSystem>();
        var orbit = CEntMan.System<GhostOrbitSystem>();
        EntityUid ghost = default, scene = default, other = default;
        await Server.WaitPost(() =>
        {
            var minds = SEntMan.System<SharedMindSystem>();
            minds.WipeMind(ServerSession.ContentData()?.Mind);
            ghost = SEntMan.SpawnAttachedTo("MobObserver", SEntMan.GetCoordinates(PlayerCoords));
            minds.TransferTo(minds.CreateMind(ServerSession.UserId).Owner, ghost);
            scene = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetCoordinates(TargetCoords));
            other = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetCoordinates(TargetCoords));
            Server.System<WGLiveEventSystem>().Report("watch-test:1",
                new WGLiveEvent(scene, "wg-live-event-combat", null, WGLiveEventUrgency.Urgent, STiming.CurTime, Kind: WGLiveEventKind.Fight), System.TimeSpan.FromMinutes(5));
        });
        await RunTicks(5);

        await Start();
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<FollowerComponent>(ghost).Following, Is.EqualTo(scene)));
        await Client.WaitAssertion(() => Assert.That(watch.Active, Is.True, "Its own orbit stopped it."));

        // By hand from the menu.
        await Client.WaitPost(() => orbit.Orbit(CEntMan.GetNetEntity(ToClient(other))));
        await Client.WaitAssertion(() =>
        {
            Assert.That(watch.Active, Is.False, "It goes on after a click in the menu.");
            Assert.That(watch.Status, Is.Null);
        });
        await RunTicks(10);

        // Turned into something else, what it watches takes the ghost along. Nobody asked for that.
        await Start();
        EntityUid mouse = default;
        await Server.WaitPost(() => mouse = SEntMan.System<PolymorphSystem>().PolymorphEntity(scene, "Mouse")!.Value);
        await Step();
        await Client.WaitAssertion(() => Assert.That(watch.Active, Is.True, "A change of body was taken for the player's doing."));
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<FollowerComponent>(ghost).Following, Is.EqualTo(mouse)));

        // From the new body, a follow by hand stops it as ever.
        await Server.WaitPost(() => SEntMan.System<FollowerSystem>().StartFollowingEntity(ghost, other));
        await Step();
        await Client.WaitAssertion(() => Assert.That(watch.Active, Is.False, "It goes on after a follow by hand from a new body."));
        await Server.WaitPost(() => SEntMan.System<PolymorphSystem>().Revert(mouse));

        // The rows it is answered with are shared for 2 s, and the last ones were without the old body.
        await RunSeconds(3);

        // By a verb, which only the follow shows.
        await Start();
        await Server.WaitPost(() => SEntMan.System<FollowerSystem>().StartFollowingEntity(ghost, other));
        await Step();
        await Client.WaitAssertion(() => Assert.That(watch.Active, Is.False, "It goes on after a follow by hand."));

        // By moving.
        await Start();
        await SetKey(EngineKeyFunctions.MoveUp, BoundKeyState.Down);
        await Step();
        await Client.WaitAssertion(() => Assert.That(watch.Active, Is.False, "It goes on while the player moves."));
        await SetKey(EngineKeyFunctions.MoveUp, BoundKeyState.Up);
        return;

        async Task Start()
        {
            await Client.WaitPost(watch.Start);
            await Step();
            await Step();
        }

        // The follow is seen between frames, so both systems get one here.
        async Task Step()
        {
            await RunTicks(10);
            await Client.WaitPost(() =>
            {
                orbit.FrameUpdate(0f);
                watch.FrameUpdate(0f);
            });
            await RunTicks(10);
        }
    }
}
