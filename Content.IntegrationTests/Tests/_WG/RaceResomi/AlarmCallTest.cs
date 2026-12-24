#nullable enable
using System.Numerics;
using Content.Server._WG.RaceResomi.AlarmCall;
using Content.Shared.Actions;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceResomi;

/// <summary>Anyone within ten tiles hears an alarm call, whoever they are, and it needs air and somewhere to point.</summary>
[TestFixture]
[TestOf(typeof(WGAlarmCallSystem))]
public sealed class AlarmCallTest
{
    [Test]
    public async Task ReachAndDirection()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ResomiTestKit.Deck(pair, air: true);
        EntityUid bird = default, near = default, far = default;
        await server.WaitPost(() =>
        {
            EntityUid Spawn(string mob, float x, float y) => entMan.Spawn(mob, new MapCoordinates(new Vector2(x, y), map.MapId));
            bird = Spawn(ResomiTestKit.Resomi, 40.5f, 40.5f);
            near = Spawn(ResomiTestKit.Human, 49.5f, 40.5f);
            far = Spawn(ResomiTestKit.Resomi, 40.5f, 54.5f);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var calls = server.System<WGAlarmCallSystem>();
            var caller = (bird, entMan.GetComponent<WGAlarmCallComponent>(bird));
            Assert.Multiple(() =>
            {
                Assert.That(calls.Hears(caller, near), Is.True);
                Assert.That(calls.Hears(caller, far), Is.False, "heard 14 tiles away by someone who isn't of the flock");
                Assert.That(calls.PointedAt(bird, At(map, 45f, 40.7f)), Is.EqualTo(Direction.East));
                Assert.That(calls.PointedAt(bird, At(map, 36f, 36f)), Is.EqualTo(Direction.SouthWest));
                Assert.That(calls.PointedAt(bird, At(map, 40.6f, 40.5f)), Is.Null, "pointed at itself");
            });
            Assert.That(calls.TryCall(caller, At(map, 40.6f, 40.5f)), Is.False);
            Assert.That(calls.TryCall(caller, At(map, 45f, 40.5f)), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NeedsAirAndHasItsCooldown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var bird = entMan.Spawn(ResomiTestKit.Resomi, new MapCoordinates(new Vector2(40.5f, 40.5f), map.MapId));
            var caller = (bird, entMan.GetComponent<WGAlarmCallComponent>(bird));
            Assert.That(server.System<WGAlarmCallSystem>().TryCall(caller, At(map, 45f, 40.5f)), Is.False, "shrieked in a vacuum");

            var action = server.ProtoMan.Index<EntityPrototype>("WGActionAlarmCall");
            Assert.That(action.TryComp<WorldTargetActionComponent>(out var target, entMan.ComponentFactory), Is.True);
            Assert.That(target?.UseDelay, Is.EqualTo(TimeSpan.FromSeconds(30)));
        });

        await pair.CleanReturnAsync();
    }

    private static EntityCoordinates At(TestMapData map, float x, float y)
    {
        return new EntityCoordinates(map.MapUid, x, y);
    }
}
