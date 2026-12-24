#nullable enable
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceOni.ThrowMe;
using Content.Server.Carrying;
using Content.Shared._WG.RaceOni.Breath;
using Content.Shared._WG.RaceOni.Feats;
using Content.Shared._WG.RaceOni.ThrowMe;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Physics;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>An Oni throws only who agreed to it, over tables and never through walls, and asks again before open space.</summary>
[TestFixture]
[TestOf(typeof(WGOniThrowSystem))]
public sealed class ThrowMeTest
{
    private const string Offer = "WGOniThrowOffer";
    private const string Wish = "WGOniThrowWish";
    private const string Bare = "WGOniThrowSpaceBare";

    /// <summary>The Oni's player offers through the menu, aims with the right mouse button and lets go.</summary>
    [Test]
    public async Task APlayerThrowsAFriendOverATable()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, oni, human) = await Setup(pair, 14);
        await server.WaitPost(() =>
        {
            for (var y = -1; y <= 1; y++)
            {
                entMan.SpawnAttachedTo("Table", OniTestFloor.At(map, 4, y));
            }
        });
        await OniTestClient.Enter(pair, oni);

        await OniTestClient.Pick<InnateVerb>(pair, human, "wg-oni-throw-verb-offer");
        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGOniLiftingComponent>(oni), Is.False, "lifted someone who never agreed");
            Assert.That(server.System<WGPlayerAskSystem>().TryAccept(human, Offer), Is.True);
        });
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGOniLiftingComponent>(oni), Is.False, "it took no time"));
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGOniLiftingComponent>(oni), Is.True, "never got them up");
            Assert.That(entMan.HasComponent<WGOniLiftedComponent>(human), Is.True);
        });

        await OniTestClient.RightButton(pair, OniTestFloor.At(map, 9), BoundKeyState.Down);
        await pair.Client.WaitAssertion(() =>
        {
            var seen = pair.Client.EntMan.GetComponent<WGOniLiftingComponent>(pair.Client.EntMan.GetEntity(entMan.GetNetEntity(oni)));
            Assert.That(seen.Spot, Is.Not.Null, "nobody sees where they will land");
            Assert.That(seen.Open, Is.False);
        });
        await OniTestClient.RightButton(pair, OniTestFloor.At(map, 9), BoundKeyState.Up);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGOniLiftedComponent>(human), Is.True, "thrown without a second of aiming"));
        await pair.RunSeconds(2.2f);

        await server.WaitAssertion(() =>
        {
            var at = entMan.GetComponent<TransformComponent>(human).LocalPosition;
            var flown = entMan.GetComponent<WGOniFlownComponent>(human);
            Assert.Multiple(() =>
            {
                Assert.That((at - OniTestFloor.At(map, 9).Position).Length(), Is.LessThan(0.6f), $"landed at {at}");
                Assert.That(flown.Flying, Is.False);
                Assert.That(entMan.GetComponent<StaminaComponent>(oni).StaminaDamage, Is.InRange(25f, 40.5f), "it should cost 40 stamina, less what came back since");
                Assert.That(entMan.HasComponent<WGOniFeatComponent>(human), Is.False);
                Assert.That(entMan.HasComponent<WGOniFeatComponent>(oni), Is.False);
                Assert.That(entMan.GetComponent<HandsComponent>(oni).CountFreeHands(), Is.EqualTo(2));
                Assert.That(Mask(entMan, human) & (int) CollisionGroup.MidImpassable, Is.Not.Zero, "walks through tables from now on");
                Assert.That(server.System<WGOniThrowSystem>().TryOffer((oni, entMan.GetComponent<WGOniThrowerComponent>(oni)), human), Is.False, "again at once");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The friend's player asks, and the Oni has to agree.</summary>
    [Test]
    public async Task APlayerAsksToBeThrown()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (_, oni, human) = await Setup(pair, 5);
        await OniTestClient.Enter(pair, human);

        await OniTestClient.Pick<Verb>(pair, oni, "wg-oni-throw-verb-wish");
        await server.WaitAssertion(() => Assert.That(server.System<WGPlayerAskSystem>().TryAccept(oni, Wish), Is.True));
        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGOniLiftedComponent>(human), Is.True));

        await OniTestClient.ClickAlert(pair, "WGOniLifted");
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGOniLiftedComponent>(human), Is.False, "can't get down");
            Assert.That(entMan.HasComponent<WGOniLiftingComponent>(oni), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Past the edge of the deck the friend is asked again, and a no keeps them aboard.</summary>
    [Test]
    public async Task OpenSpaceNeedsASecondYes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, oni, human) = await Setup(pair, 3);
        await OniTestClient.Enter(pair, oni);
        await Lift(pair, oni, human);

        await OniTestClient.RightButton(pair, OniTestFloor.At(map, 12), BoundKeyState.Down);
        await OniTestClient.RightButton(pair, OniTestFloor.At(map, 12), BoundKeyState.Up);
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            var lifting = entMan.GetComponent<WGOniLiftingComponent>(oni);
            Assert.That(lifting.Open, Is.True);
            Assert.That(lifting.Asking, Is.Not.Null, "nobody asked them");
            Assert.That(entMan.GetComponent<TransformComponent>(human).GridUid, Is.EqualTo(map.Grid.Owner));
            Assert.That(server.System<WGPlayerAskSystem>().TryAccept(human, "WGOniThrowSpaceSealed"), Is.False, "told someone in shirtsleeves that they are dressed for it");
            Assert.That(server.System<WGPlayerAskSystem>().TryAccept(human, Bare), Is.True);
        });
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(human).GridUid, Is.Null, "never left the deck");
            Assert.That(entMan.GetComponent<PhysicsComponent>(human).LinearVelocity.Length(), Is.GreaterThan(1f), "stopped in the middle of nothing");
            Assert.That(entMan.GetComponent<TransformComponent>(oni).GridUid, Is.EqualTo(map.Grid.Owner), "the Oni went along");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AShoveDropsTheFriend()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, oni, human) = await Setup(pair, 5);
        await Lift(pair, oni, human);

        await server.WaitAssertion(() =>
        {
            var shover = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, -1));
            server.System<SharedCombatModeSystem>().SetInCombatMode(shover, true);
            server.System<SharedMeleeWeaponSystem>().AttemptDisarmAttack(shover, shover, entMan.GetComponent<MeleeWeaponComponent>(shover), oni);
            Assert.That(entMan.HasComponent<WGOniLiftingComponent>(oni), Is.False, "a shove that was only tried did nothing");
            Assert.That(entMan.HasComponent<WGOniFeatComponent>(human), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WallsAndDoorsStopItAndTablesDoNot()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, oni, human) = await Setup(pair, 12);
        var flight = server.System<WGOniFlightSystem>();
        var transform = server.System<SharedTransformSystem>();

        EntityUid obstacle = default;
        await server.WaitPost(() =>
        {
            entMan.SpawnAttachedTo("Table", OniTestFloor.At(map, 9));
            obstacle = entMan.SpawnAttachedTo("Railing", OniTestFloor.At(map, 4));
        });
        await pair.RunTicksSync(3);

        foreach (var solid in new[] { "WallSolid", "Window", "Airlock" })
        {
            await server.WaitAssertion(() =>
            {
                var from = transform.GetMapCoordinates(oni);
                var aim = transform.ToMapCoordinates(OniTestFloor.At(map, 9));
                Assert.That(flight.TryPlan(oni, human, from, aim, 10f, out var free), Is.True);
                Assert.That(free!.Value.End.Position.X - from.Position.X, Is.InRange(7.4f, 9f), "landed on the table, or a railing stopped it");
                Assert.That(free.Value.Open, Is.False);

                entMan.DeleteEntity(obstacle);
                obstacle = entMan.SpawnAttachedTo(solid, OniTestFloor.At(map, 4));
            });
            await pair.RunTicksSync(3);

            await server.WaitAssertion(() =>
            {
                var from = transform.GetMapCoordinates(oni);
                var aim = transform.ToMapCoordinates(OniTestFloor.At(map, 9));
                Assert.That(flight.TryPlan(oni, human, from, aim, 10f, out var stopped), Is.True);
                Assert.That(stopped!.Value.End.Position.X - from.Position.X, Is.LessThan(3.5f), $"flew through a {solid}");
                entMan.DeleteEntity(obstacle);
                obstacle = entMan.SpawnAttachedTo("Railing", OniTestFloor.At(map, 4));
            });
            await pair.RunTicksSync(3);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A breath pays in place of stamina, and whoever lands can't shoot for a second.</summary>
    [Test]
    public async Task ABreathPaysAndTheLandingIsDizzy()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, oni, human) = await Setup(pair, 8);
        await OniTestClient.Enter(pair, oni);
        EntityUid gun = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGOniBreathSystem>().TryGather((oni, entMan.GetComponent<WGOniBreathComponent>(oni))), Is.True);
            gun = entMan.SpawnAttachedTo("WeaponPistolMk58", OniTestFloor.At(map, -2));
        });
        await Lift(pair, oni, human);
        await OniTestClient.RightButton(pair, OniTestFloor.At(map, 6), BoundKeyState.Down);
        await OniTestClient.RightButton(pair, OniTestFloor.At(map, 6), BoundKeyState.Up);

        var shotInAir = false;
        var landed = false;
        for (var i = 0; i < 90 && !landed; i++)
        {
            await pair.RunTicksSync(1);
            await server.WaitPost(() =>
            {
                if (!entMan.TryGetComponent<WGOniFlownComponent>(human, out var flown))
                    return;

                landed = !flown.Flying;
                shotInAir |= MayShoot(entMan, human, gun);
            });
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(landed, Is.True, "never flew");
            Assert.That(shotInAir, Is.False, "shot in the air or right after");
            Assert.That(entMan.GetComponent<WGOniBreathComponent>(oni).Count, Is.Zero);
            Assert.That(entMan.GetComponent<StaminaComponent>(oni).StaminaDamage, Is.Zero, "paid with both");
        });
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() => Assert.That(MayShoot(entMan, human, gun), Is.True, "never shoots again"));

        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever they carry never agreed to it, so they aren't lifted, and are put down if it happens later.</summary>
    [Test]
    public async Task NobodyFliesWithAPassenger()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, oni, human) = await Setup(pair, 5);
        EntityUid passenger = default;
        await server.WaitAssertion(() =>
        {
            passenger = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, -2));
            entMan.AddComponent<CarryingComponent>(human).Carried = passenger;
            Assert.That(server.System<WGOniThrowSystem>().TryOffer((oni, entMan.GetComponent<WGOniThrowerComponent>(oni)), human), Is.False);
            entMan.RemoveComponent<CarryingComponent>(human);
        });

        await Lift(pair, oni, human);
        await server.WaitPost(() => entMan.AddComponent<CarryingComponent>(human).Carried = passenger);
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGOniLiftingComponent>(oni), Is.False, "held up two people"));

        await pair.CleanReturnAsync();
    }

    /// <summary>A friend whose thrower is gone, however that came about, is free again.</summary>
    [Test]
    public async Task NobodyStaysUpWithoutAThrower()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (_, oni, human) = await Setup(pair, 5);
        await server.WaitPost(() =>
        {
            entMan.AddComponent<WGOniLiftedComponent>(human).Thrower = oni;
            entMan.DeleteEntity(oni);
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGOniLiftedComponent>(human), Is.False, "held up by nobody"));

        await pair.CleanReturnAsync();
    }

    /// <summary>Coming down near the spot puts them on it, but not from afar and not through a wall.</summary>
    [TestCase(1.9f, false, true)]
    [TestCase(1.9f, true, false)]
    [TestCase(3f, false, false)]
    public async Task TheLandingOnlySnapsCloseBy(float off, bool wall, bool snaps)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, oni, human) = await Setup(pair, 14);
        var flight = server.System<WGOniFlightSystem>();
        var transform = server.System<SharedTransformSystem>();
        var spot = OniTestFloor.At(map, 7);
        var down = spot.Offset(new Vector2(off, 0f));

        await server.WaitAssertion(() =>
        {
            Assert.That(flight.TryPlan(oni, human, transform.GetMapCoordinates(oni), transform.ToMapCoordinates(spot), 10f, out var plan), Is.True);
            flight.Launch(oni, human, plan!.Value, entMan.GetComponent<WGOniThrowerComponent>(oni));
            if (wall)
                entMan.SpawnAttachedTo("WallSolid", OniTestFloor.At(map, 8));
        });
        await pair.RunTicksSync(2);

        await server.WaitPost(() =>
        {
            transform.SetCoordinates(human, down);
            entMan.GetComponent<WGOniFlownComponent>(human).Lands = server.Timing.CurTime;
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var at = entMan.GetComponent<TransformComponent>(human).LocalPosition;
            Assert.That(entMan.GetComponent<WGOniFlownComponent>(human).Flying, Is.False);
            Assert.That((at - (snaps ? spot : down).Position).Length(), Is.LessThan(0.6f), $"came down at {at}");
        });

        await pair.CleanReturnAsync();
    }

    private static bool MayShoot(IEntityManager entMan, EntityUid user, EntityUid gun)
    {
        var shot = new ShotAttemptedEvent { User = user, Used = (gun, entMan.GetComponent<GunComponent>(gun)) };
        entMan.EventBus.RaiseLocalEvent(user, ref shot);
        return !shot.Cancelled;
    }

    private static int Mask(IEntityManager entMan, EntityUid uid)
    {
        var mask = 0;
        foreach (var fixture in entMan.GetComponent<FixturesComponent>(uid).Fixtures.Values)
        {
            mask |= fixture.CollisionMask;
        }

        return mask;
    }

    /// <summary>Has an Oni offer, the friend agree and the lift run its course.</summary>
    private static async Task Lift(TestPair pair, EntityUid oni, EntityUid friend)
    {
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGOniThrowSystem>().TryOffer((oni, server.EntMan.GetComponent<WGOniThrowerComponent>(oni)), friend), Is.True);
            Assert.That(server.System<WGPlayerAskSystem>().TryAccept(friend, Offer), Is.True);
        });
        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() => Assert.That(server.EntMan.HasComponent<WGOniLiftingComponent>(oni), Is.True, "never got them up"));
    }

    /// <summary>An Oni and a friend at the west end of a floor that goes on to tile <paramref name="last"/> in the east.</summary>
    private static async Task<(TestMapData Map, EntityUid Oni, EntityUid Human)> Setup(TestPair pair, int last)
    {
        var server = pair.Server;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);
        EntityUid oni = default, human = default;
        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            for (var x = 4; x <= last; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                }
            }

            oni = OniTestFloor.Body(server.EntMan, "MobOni", OniTestFloor.At(map, 0));
            human = OniTestFloor.Body(server.EntMan, "MobHuman", OniTestFloor.At(map, 1));
        });
        await pair.RunTicksSync(5);
        return (map, oni, human);
    }
}
