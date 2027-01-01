#nullable enable
using System.Numerics;
using Content.Server._WG.RaceRodentia.AlarmSqueak;
using Content.Shared.Actions;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceRodentia;

/// <summary>Everyone within 15 tiles hears an alarm squeak, and only those who understand Squeakish know what it means.</summary>
[TestFixture]
[TestOf(typeof(WGAlarmSqueakSystem))]
public sealed class AlarmSqueakTest
{
    [Test]
    public async Task WhoHearsWhat()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await RodentiaTestKit.Deck(pair, air: true);
        var system = server.System<WGAlarmSqueakSystem>();

        EntityUid caller = default, kin = default, human = default, far = default;
        await server.WaitPost(() =>
        {
            EntityUid Spawn(string mob, float x, float y) => entMan.Spawn(mob, new MapCoordinates(new Vector2(x, y), map.MapId));
            caller = Spawn(RodentiaTestKit.Rodentia, 40.5f, 40.5f);
            kin = Spawn(RodentiaTestKit.Rodentia, 40.5f, 50.5f);
            human = Spawn("MobHuman", 50.5f, 40.5f);
            far = Spawn(RodentiaTestKit.Rodentia, 40.5f, 24.5f);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var squeaker = (caller, entMan.GetComponent<WGAlarmSqueakComponent>(caller));
            Assert.Multiple(() =>
            {
                Assert.That(system.Hears(squeaker, kin), Is.EqualTo(WGSqueakHeard.Meaning));
                Assert.That(system.Hears(squeaker, human), Is.EqualTo(WGSqueakHeard.Sound), "a Human knows Squeakish");
                Assert.That(system.Hears(squeaker, far), Is.EqualTo(WGSqueakHeard.No), "heard 16 tiles away");
            });
            Assert.That(system.TrySqueak(squeaker), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NeedsAir()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var caller = entMan.Spawn(RodentiaTestKit.Rodentia, new MapCoordinates(new Vector2(40.5f, 40.5f), map.MapId));
            Assert.That(server.System<WGAlarmSqueakSystem>().TrySqueak((caller, entMan.GetComponent<WGAlarmSqueakComponent>(caller))), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HasItsCooldownAndItsRace()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            var action = prototypes.Index<EntityPrototype>("WGActionAlarmSqueak");
            Assert.That(action.TryComp<InstantActionComponent>(out var instant, entMan.ComponentFactory), Is.True);
            Assert.That(instant?.UseDelay, Is.EqualTo(TimeSpan.FromSeconds(45)));
            foreach (var other in new[] { "MobHuman", "MobResomi", "MobFelinid", "MobGoblin" })
            {
                Assert.That(prototypes.Index<EntityPrototype>(other).HasComp<WGAlarmSqueakComponent>(entMan.ComponentFactory), Is.False, other);
            }
        });

        await pair.CleanReturnAsync();
    }
}
