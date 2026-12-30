#nullable enable
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceOni.HoldDoor;
using Content.Shared._WG.RaceOni.HoldDoor;
using Content.Shared.ActionBlocker;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>An Oni keeps a fire shutter open for as long as they hold it, and pries airlocks open for free.</summary>
[TestFixture]
[TestOf(typeof(WGHoldDoorSystem))]
public sealed class HoldDoorTest
{
    [Test]
    public async Task HoldsUntilLetGo()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var system = server.System<WGHoldDoorSystem>();
        var doors = server.System<SharedDoorSystem>();
        var transform = server.System<SharedTransformSystem>();

        EntityUid oni = default, other = default, door = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, -1));
            other = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, -2));
            door = entMan.SpawnAttachedTo("Firelock", OniTestFloor.At(map, 0));
            doors.StartClosing(door);
        });
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(State(entMan, door), Is.EqualTo(DoorState.Closed), "the test door never shut");
            Assert.That(system.TryStart(Holder(entMan, oni), door), Is.True);
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(State(entMan, door), Is.EqualTo(DoorState.Open));
                Assert.That(entMan.GetComponent<PhysicsComponent>(door).CanCollide, Is.False);
                Assert.That(entMan.HasComponent<WGHoldingDoorComponent>(oni), Is.True);
                Assert.That(entMan.GetComponent<HandsComponent>(oni).CountFreeHands(), Is.Zero);
                Assert.That(entMan.GetComponent<StaminaComponent>(oni).StaminaDamage, Is.GreaterThan(5f));
                Assert.That(entMan.GetComponent<TransformComponent>(oni).LocalPosition,
                    Is.EqualTo(entMan.GetComponent<TransformComponent>(door).LocalPosition), "not in the gap");
                Assert.That(doors.TryClose(door), Is.False);
                Assert.That(server.System<ActionBlockerSystem>().CanAttack(oni, other), Is.False, "fought while holding a door");
                Assert.That(server.System<PullingSystem>().CanPull(oni, other), Is.False, "grabbed someone while holding a door");
            });

            var shove = new DisarmedEvent(oni, other, 0f);
            entMan.EventBus.RaiseLocalEvent(oni, ref shove);
            Assert.That(entMan.HasComponent<WGHoldingDoorComponent>(oni), Is.False, "held on through a shove");
            Assert.That(system.CanHold(Holder(entMan, oni), door, out _), Is.False, "held it again at once");
        });
        await pair.RunSeconds(2);

        // It waits for the gap to clear, then comes down.
        await server.WaitPost(() => transform.SetCoordinates(oni, OniTestFloor.At(map, -1)));
        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(State(entMan, door), Is.EqualTo(DoorState.Closed));
            Assert.That(entMan.HasComponent<WGDoorComingDownComponent>(door), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A dead airlock opens at once and stays open, one with power takes longer and shuts by itself. Neither costs stamina.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task PriesAirlocksForFree(bool powered)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var system = server.System<WGHoldDoorSystem>();

        EntityUid oni = default, door = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, -1));
            door = entMan.SpawnAttachedTo("Airlock", OniTestFloor.At(map, 0));
            server.System<SharedPowerReceiverSystem>().SetNeedsPower(door, !powered);
        });
        await pair.RunSeconds(1);

        var stamina = 0f;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<AirlockComponent>(door).Powered, Is.EqualTo(powered), "the test airlock has the wrong power");
            Assert.That(State(entMan, door), Is.EqualTo(DoorState.Closed), "the test airlock isn't shut");
            stamina = entMan.GetComponent<StaminaComponent>(oni).StaminaDamage;
            Assert.That(system.TryStart(Holder(entMan, oni), door), Is.True, "can't pry it");
        });

        // Half the time isn't enough for either.
        var time = powered ? 9f : 1f;
        await pair.RunSeconds(time / 2f);
        await server.WaitAssertion(() => Assert.That(State(entMan, door), Is.EqualTo(DoorState.Closed), "it gave way early"));
        await WaitFor(pair, door, DoorState.Open, time + 5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(State(entMan, door), Is.EqualTo(DoorState.Open), "it never opened");
            Assert.That(entMan.GetComponent<StaminaComponent>(oni).StaminaDamage, Is.EqualTo(stamina), "it cost stamina");
            Assert.That(entMan.GetComponent<HandsComponent>(oni).CountFreeHands(), Is.EqualTo(2), "it kept their hands");
            Assert.That(entMan.HasComponent<WGHoldingDoorComponent>(oni), Is.False, "they hold it as well");
            Assert.That(system.TryStart(Holder(entMan, oni), door), Is.False, "pried an open airlock");
        });

        // Longer than an airlock with power waits before it shuts.
        await WaitFor(pair, door, DoorState.Closed, 10f);
        await server.WaitAssertion(() =>
            Assert.That(State(entMan, door), Is.EqualTo(powered ? DoorState.Closed : DoorState.Open), "it did the wrong thing afterwards"));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RefusesLockedDoors()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var system = server.System<WGHoldDoorSystem>();
        var doors = server.System<SharedDoorSystem>();
        var power = server.System<SharedPowerReceiverSystem>();

        EntityUid oni = default, airlock = default, shutter = default, blast = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            airlock = entMan.SpawnAttachedTo("Airlock", OniTestFloor.At(map, 0, 1));
            shutter = entMan.SpawnAttachedTo("Firelock", OniTestFloor.At(map, -1));
            blast = entMan.SpawnAttachedTo("BlastDoor", OniTestFloor.At(map, 1));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.CanPry(Holder(entMan, oni), airlock, out _), Is.True, "a dead airlock can't be pried");
            Assert.That(system.CanHold(Holder(entMan, oni), airlock, out _), Is.False, "held an airlock");
            Assert.That(system.CanPry(Holder(entMan, oni), blast, out _), Is.False, "pried a blast door");
            Assert.That(system.CanHold(Holder(entMan, oni), blast, out _), Is.False, "held a blast door");
            Assert.That(system.CanHold(Holder(entMan, oni), shutter, out _), Is.True);
            doors.SetState(shutter, DoorState.Welded);
            Assert.That(system.CanHold(Holder(entMan, oni), shutter, out _), Is.False, "held a welded shutter");
            doors.SetState(airlock, DoorState.Welded);
            Assert.That(system.CanPry(Holder(entMan, oni), airlock, out _), Is.False, "pried a welded airlock");
            doors.SetState(airlock, DoorState.Closed);
            power.SetNeedsPower(airlock, false);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.CanPry(Holder(entMan, oni), airlock, out _), Is.True, "power stopped them");
            Assert.That(doors.TrySetBoltDown((airlock, entMan.GetComponent<DoorBoltComponent>(airlock)), true), Is.True);
            Assert.That(system.CanPry(Holder(entMan, oni), airlock, out _), Is.False, "pried a bolted airlock with power");
            power.SetNeedsPower(airlock, true);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<AirlockComponent>(airlock).Powered, Is.False, "the test airlock kept its power");
            Assert.That(system.CanPry(Holder(entMan, oni), airlock, out _), Is.False, "pried a bolted airlock");
        });

        await pair.CleanReturnAsync();
    }

    [TestCase("Airlock", false)]
    [TestCase("Airlock", true)]
    [TestCase("WindoorSecure", false)]
    [TestCase("Railing", false)]
    [TestCase("ShuttersNormal", false)]
    [TestCase("BlastDoor", false)]
    public async Task NothingElseMayFillTheDoorway(string id, bool bolted)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var system = server.System<WGHoldDoorSystem>();

        EntityUid oni = default, shutter = default, other = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, -1));
            shutter = entMan.SpawnAttachedTo("Firelock", OniTestFloor.At(map, 0));
            other = entMan.SpawnAttachedTo(id, OniTestFloor.At(map, 0));
            if (bolted)
                server.System<SharedPowerReceiverSystem>().SetNeedsPower(other, false);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            if (bolted)
                Assert.That(server.System<SharedDoorSystem>().TrySetBoltDown((other, entMan.GetComponent<DoorBoltComponent>(other)), true), Is.True);

            Assert.That(State(entMan, shutter), Is.EqualTo(DoorState.Open));
            Assert.That(system.CanHold(Holder(entMan, oni), shutter, out var reason), Is.False);
            Assert.That(reason, Is.EqualTo(Loc.GetString("wg-oni-door-refuse-blocked")));
            Assert.That(system.TryStart(Holder(entMan, oni), shutter), Is.False);
            Assert.That(system.TryHold(Holder(entMan, oni), shutter), Is.False);
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGHoldingDoorComponent>(oni), Is.False);
            Assert.That(entMan.GetComponent<TransformComponent>(oni).LocalPosition, Is.EqualTo(OniTestFloor.At(map, -1).Position), "moved the holder");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StepsOnlyWhereItCouldWalk()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var system = server.System<WGHoldDoorSystem>();
        var transform = server.System<SharedTransformSystem>();

        EntityUid oni = default, shutter = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, -1, 1));
            shutter = entMan.SpawnAttachedTo("Firelock", OniTestFloor.At(map, 0));
            entMan.SpawnAttachedTo("WallSolid", OniTestFloor.At(map, 0, 1));
            entMan.SpawnAttachedTo("WallSolid", OniTestFloor.At(map, 0, -1));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.CanHold(Holder(entMan, oni), shutter, out var reason), Is.False, "cut the corner of a wall");
            Assert.That(reason, Is.EqualTo(Loc.GetString("wg-oni-door-refuse-reach")));

            transform.SetCoordinates(oni, OniTestFloor.At(map, -1));
            Assert.That(system.TryHold(Holder(entMan, oni), shutter), Is.True);

            // Something shuts in the doorway before the step.
            entMan.SpawnAttachedTo("ShuttersNormal", OniTestFloor.At(map, 0));
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGHoldingDoorComponent>(oni), Is.False, "held a doorway that filled up");
            Assert.That(entMan.GetComponent<TransformComponent>(oni).LocalPosition, Is.EqualTo(OniTestFloor.At(map, -1).Position), "moved into a shut door");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EndsWithTheHoldersAndWithTheDoor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var system = server.System<WGHoldDoorSystem>();
        var doors = server.System<SharedDoorSystem>();

        EntityUid first = default, second = default, third = default, door = default, lost = default;
        await server.WaitPost(() =>
        {
            first = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, -1));
            second = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 1));
            third = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 3));
            door = entMan.SpawnAttachedTo("Firelock", OniTestFloor.At(map, 0));
            lost = entMan.SpawnAttachedTo("Firelock", OniTestFloor.At(map, 2));
            doors.StartClosing(door);
            doors.StartClosing(lost);
        });
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.TryHold(Holder(entMan, first), door), Is.True);
            Assert.That(system.TryHold(Holder(entMan, second), door), Is.True, "two can't share a door");
            Assert.That(system.TryHold(Holder(entMan, third), lost), Is.True);
        });
        await pair.RunSeconds(2);

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(first);
            entMan.DeleteEntity(lost);
        });
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(State(entMan, door), Is.EqualTo(DoorState.Open), "one of two let go and it came down");
            Assert.That(entMan.HasComponent<WGHoldingDoorComponent>(second), Is.True);
            Assert.That(entMan.HasComponent<WGHoldingDoorComponent>(third), Is.False, "still holding a door that is gone");
            Assert.That(entMan.GetComponent<HandsComponent>(third).CountFreeHands(), Is.EqualTo(2));
            entMan.DeleteEntity(second);
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() => Assert.That(State(entMan, door), Is.EqualTo(DoorState.Closed), "nobody holds it and it is still up"));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ArmsGiveOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var system = server.System<WGHoldDoorSystem>();

        EntityUid oni = default, door = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, -1));
            door = entMan.SpawnAttachedTo("Firelock", OniTestFloor.At(map, 0));
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(system.TryHold(Holder(entMan, oni), door), Is.True);
            entMan.GetComponent<StaminaComponent>(oni).StaminaDamage = 121f;
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGHoldingDoorComponent>(oni), Is.False);
            Assert.That(entMan.GetComponent<StaminaComponent>(oni).Critical, Is.False, "collapsed instead of letting go");
            // It was up before anyone took hold of it and nothing tried to shut it, so it stays up.
            Assert.That(entMan.HasComponent<WGDoorComingDownComponent>(door), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    private static Entity<WGDoorHolderComponent> Holder(IEntityManager entMan, EntityUid oni)
    {
        return (oni, entMan.GetComponent<WGDoorHolderComponent>(oni));
    }

    /// <summary>Runs until a door is in a state, or for so many seconds.</summary>
    private static async Task WaitFor(TestPair pair, EntityUid door, DoorState state, float seconds)
    {
        for (var waited = 0f; waited < seconds && State(pair.Server.EntMan, door) != state; waited += 0.25f)
        {
            await pair.RunSeconds(0.25f);
        }
    }

    private static DoorState State(IEntityManager entMan, EntityUid door)
    {
        return entMan.GetComponent<DoorComponent>(door).State;
    }
}
