#nullable enable
using System.Numerics;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceCanine.Pack;
using Content.Server._WG.RaceCanine.StandGuard;
using Content.Shared._WG.Numob;
using Content.Shared._WG.Vigil;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceCanine;

/// <summary>A Canine on guard learns the side a stranger comes from but not a packmate, warns with a bark, and stops when its hands are used.</summary>
[TestFixture]
[TestOf(typeof(WGStandGuardSystem))]
public sealed class StandGuardTest
{
    [Test]
    public async Task HearsStrangersOnly()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FarHowlTest.Airy(pair);
        var guards = server.System<WGStandGuardSystem>();
        var pack = server.System<WGPackSystem>();

        EntityUid dog = default, sleeper = default, mate = default, stranger = default, far = default;
        await server.WaitPost(() =>
        {
            EntityUid Spawn(string mob, float x, float y)
            {
                var uid = entMan.Spawn(mob, new MapCoordinates(new Vector2(20f + x, 20f + y), map.MapId));
                server.System<SharedGodmodeSystem>().EnableGodmode(uid);
                return uid;
            }

            dog = Spawn("WGMobCanine", 0f, 0f);
            sleeper = Spawn("MobHuman", 0f, 1.5f);
            mate = Spawn("MobHuman", 0f, -5f);
            stranger = Spawn("MobHuman", 5f, 0f);
            far = Spawn("MobHuman", -9f, 0f);
        });
        await CanineTestPlayers.Play(pair, mate);
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(pack.TryAsk((dog, entMan.GetComponent<WGPackComponent>(dog)), mate), Is.True);
            Assert.That(server.System<WGPlayerAskSystem>().TryAccept(mate, "WGPackAsk"), Is.True);

            var guard = (dog, entMan.GetComponent<WGStandGuardComponent>(dog));
            Assert.That(guards.TryGuard(guard, stranger), Is.False, "guarded someone five tiles off");
            Assert.That(guards.TryGuard(guard, sleeper), Is.True);
            Assert.That(entMan.HasComponent<WGVigilActiveComponent>(dog), Is.False, "it took no time to settle");
            Assert.That(guards.Warn(guard), Is.Zero, "warned before it had settled");
        });
        await pair.RunSeconds(11);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGVigilActiveComponent>(dog), Is.True, "it never settled");
            Step(mate);
            Step(far);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGStandGuardComponent>(dog).Heard, Is.Null, "a packmate, or someone out of range, set it off");
            Step(stranger);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            var guard = (dog, entMan.GetComponent<WGStandGuardComponent>(dog));
            Assert.That(guard.Item2.Heard, Is.EqualTo(Direction.East));
            Assert.That(guards.Warn(guard), Is.EqualTo(2), "the pack and the one guarded were not both warned");
            Assert.That(guards.Warn(guard), Is.Zero, "warned twice at once");

            server.System<SharedInteractionSystem>().InteractHand(dog, sleeper);
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGVigilActiveComponent>(dog), Is.False, "it went on guarding with its hands busy");
            Assert.That(entMan.GetComponent<WGStandGuardComponent>(dog).Guarded, Is.Null);
        });

        await pair.CleanReturnAsync();

        void Step(EntityUid uid)
        {
            var step = new MobFootstepEvent(uid);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref step);
        }
    }
}
