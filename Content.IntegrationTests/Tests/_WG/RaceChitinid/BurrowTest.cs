#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.RaceVulpkanin;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceChitinid.DigIn;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Shuttles.Events;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions.Events;
using Content.Shared.Atmos;
using Content.Shared.Explosion;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Movement.Events;
using Content.Shared.Damage;
using NUnit.Framework;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using static Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios.WolfmedScenario;

namespace Content.IntegrationTests.Tests._WG.RaceChitinid;

/// <summary>A burrow is dug in soft planet ground, holds two, keeps them warm and out of the way, and always lets them out.</summary>
[TestFixture]
[TestOf(typeof(WGBurrowSystem))]
public sealed class BurrowTest : ChitinidTestBase
{
    private const string Digger = "WGTestQuickBurrower";
    private const string Alert = "WGBurrowVisitor";
    private static readonly Vector2i Spot = new(4, 4);

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestQuickBurrower
  parent: MobChitinid
  components:
  - type: WGBurrowDigger
    digTime: 1
";

    private WGBurrowSystem Burrows => SEntMan.System<WGBurrowSystem>();
    private SharedTransformSystem Transforms => SEntMan.System<SharedTransformSystem>();

    [Test]
    public async Task OnlyInLastingSoftGround()
    {
        var map = await VulpkaninCacheTest.SetupGround(Pair, lasts: true);
        var passing = await VulpkaninCacheTest.SetupGround(Pair, lasts: false);
        var deck = await CreateTestMap();
        EntityUid ant = default;
        await Server.WaitAssertion(() =>
        {
            LayDeck(deck, 2);
            ant = SEntMan.SpawnAttachedTo(Digger, VulpkaninCacheTest.At(map, Spot));
            var fleeting = SEntMan.SpawnAttachedTo(Digger, VulpkaninCacheTest.At(passing, Spot));
            var aboard = Place(Digger, deck, 0);
            Assert.Multiple(() =>
            {
                Assert.That(Burrows.TryDig(DiggerOf(fleeting)), Is.False, "it dug in ground that goes away.");
                Assert.That(Burrows.TryDig(DiggerOf(aboard)), Is.False, "it dug through a deck.");
            });
        });
        await RunSeconds(0.5f);

        var first = await Dig(ant);
        await Server.WaitPost(() => Transforms.SetCoordinates(ant, VulpkaninCacheTest.At(map, new Vector2i(6, 6))));
        await RunSeconds(0.5f);
        var second = await Dig(ant);

        await Server.WaitAssertion(() =>
        {
            Assert.That(second, Is.Not.EqualTo(first));
            Assert.That(SEntMan.EntityExists(first), Is.False, "one digger has two burrows.");
        });
    }

    [Test]
    public async Task HoldsTheDiggerAndOneFriend()
    {
        var map = await VulpkaninCacheTest.SetupGround(Pair, lasts: true);
        EntityUid ant = default, friend = default, third = default;
        await Server.WaitPost(() =>
        {
            ant = SEntMan.SpawnAttachedTo(Digger, VulpkaninCacheTest.At(map, Spot));
            friend = SEntMan.SpawnAttachedTo("MobHuman", VulpkaninCacheTest.At(map, Spot + new Vector2i(1, 0)));
            third = SEntMan.SpawnAttachedTo("MobHuman", VulpkaninCacheTest.At(map, Spot + new Vector2i(-1, 0)));

            // A blizzard's cold.
            var mix = new GasMixture(Atmospherics.CellVolume) { Temperature = 250f };
            mix.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            mix.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            SEntMan.System<AtmosphereSystem>().SetMapAtmosphere(map, false, mix);
        });
        await RunSeconds(0.5f);
        var burrow = await Dig(ant);
        await ClimbIn(burrow, ant);

        await Server.WaitAssertion(() =>
        {
            Assert.That(IsIn(ant, burrow), Is.True, "the digger didn't get in.");
            Assert.That(Burrows.TryClimbIn(BurrowOf(burrow), friend), Is.True);
        });
        await RunSeconds(2.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(IsIn(friend, burrow), Is.False, "the friend didn't wait for a yes.");
            Assert.That(SEntMan.System<WGPlayerAskSystem>().TryAccept(ant, Alert), Is.True);
        });
        await RunSeconds(2.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(IsIn(friend, burrow), Is.True, "the friend didn't get in.");
            Assert.That(Burrows.TryClimbIn(BurrowOf(burrow), third), Is.False, "three fit in.");

            var air = SEntMan.System<AtmosphereSystem>().GetContainingMixture(ant);
            Assert.That(air, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(air!.Temperature, Is.GreaterThan(290f), "it is as cold inside as out.");
                Assert.That(air!.Pressure, Is.GreaterThan(90f), "there is no air inside.");
            });

            var blocker = SEntMan.System<ActionBlockerSystem>();
            var pen = SEntMan.SpawnAttachedTo("Pen", VulpkaninCacheTest.At(map, Spot));
            var held = SEntMan.SpawnAttachedTo("Pen", VulpkaninCacheTest.At(map, Spot));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(ant, held, checkActionBlocker: false), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(blocker.CanInteract(ant, pen), Is.False, "it reached outside.");
                Assert.That(blocker.CanInteract(ant, third), Is.False, "it reached someone outside.");
                Assert.That(blocker.CanInteract(ant, friend), Is.True);
                Assert.That(blocker.CanInteract(ant, held), Is.True);
                Assert.That(blocker.CanThrow(ant, held), Is.False, "it threw something out.");
            });

            Assert.That(SEntMan.System<SharedHandsSystem>().TryDrop(ant, held, checkActionBlocker: false), Is.True);
            Assert.That(Parent(held), Is.EqualTo(burrow), "it dropped something out of the hole.");
        });
    }

    [Test]
    public async Task ClimbingOutTakesTwoSeconds()
    {
        var map = await VulpkaninCacheTest.SetupGround(Pair, lasts: true);
        var (ant, burrow) = await DigAndEnter(map);

        await Server.WaitPost(() =>
        {
            var move = new ContainerRelayMovementEntityEvent(ant);
            SEntMan.EventBus.RaiseLocalEvent(burrow, ref move);
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(IsIn(ant, burrow), Is.True, "it was out at once."));
        await RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Parent(ant), Is.EqualTo(map));
            Assert.That(SEntMan.HasComponent<WGInBurrowComponent>(ant), Is.False);
            Assert.That(SEntMan.EntityExists(burrow), Is.True, "it fell in behind them.");

            var comp = SEntMan.GetComponent<WGBurrowComponent>(burrow);
            Assert.That((comp.FallsAt - SGameTiming.CurTime).TotalMinutes, Is.EqualTo(20).Within(0.1));
            comp.FallsAt = SGameTiming.CurTime;
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(burrow), Is.False, "an empty burrow stands forever."));
    }

    [TestCase("WGActionBioSpines", false)]
    [TestCase("ActionModSphereMissiles", false)]
    [TestCase("ActionModPowerKick", false)]
    [TestCase("ActionActivateEmpImplant", false)]
    [TestCase("ActionRepulse", false)]
    [TestCase("ActionToggleInternals", true)]
    [TestCase("ActionWake", true)]
    public async Task ActionsStayInside(string prototype, bool works)
    {
        var map = await VulpkaninCacheTest.SetupGround(Pair, lasts: true);
        var (ant, _) = await DigAndEnter(map);

        await Server.WaitAssertion(() =>
        {
            var human = SEntMan.SpawnAttachedTo("MobHuman", VulpkaninCacheTest.At(map, Spot + new Vector2i(2, 0)));
            var action = SEntMan.Spawn(prototype);
            Assert.Multiple(() =>
            {
                Assert.That(Refused(action, ant), Is.EqualTo(!works), "from inside");
                Assert.That(Refused(action, human), Is.False, "from outside");
            });
            SEntMan.DeleteEntity(action);
        });
    }

    /// <summary>A crate on the mound moves nobody. A wall on it lets them out beside it, and not past a second one.</summary>
    [Test]
    public async Task ComesOutWhereItWentIn()
    {
        var map = await VulpkaninCacheTest.SetupGround(Pair, lasts: true);
        var (ant, burrow) = await DigAndEnter(map);
        await Server.WaitAssertion(() =>
        {
            SEntMan.SpawnAttachedTo("CrateGenericSteel", VulpkaninCacheTest.At(map, Spot));
            Hurt(burrow, "Blunt", 12);
            Assert.That(TileOf(ant), Is.EqualTo(Spot), "a crate moved them.");
        });
        await RunSeconds(0.5f);

        var other = Spot + new Vector2i(0, -3);
        await Server.WaitPost(() => Transforms.SetCoordinates(ant, VulpkaninCacheTest.At(map, other)));
        await RunSeconds(0.5f);
        burrow = await Dig(ant);
        await ClimbIn(burrow, ant);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsIn(ant, burrow), Is.True, "Precondition: the digger didn't get in.");
            foreach (var step in new[] { Vector2i.Zero, new Vector2i(0, 1), new Vector2i(1, 0), new Vector2i(-1, 0) })
            {
                SEntMan.SpawnAttachedTo("WallSolid", VulpkaninCacheTest.At(map, other + step));
            }

            Hurt(burrow, "Blunt", 12);
            Assert.That(TileOf(ant), Is.EqualTo(other + new Vector2i(0, -1)), "they went through a wall.");
        });
    }

    [Test]
    public async Task HardBlowOpensIt()
    {
        var map = await VulpkaninCacheTest.SetupGround(Pair, lasts: true);
        var (ant, burrow) = await DigAndEnter(map);

        await Server.WaitAssertion(() =>
        {
            Hurt(burrow, "Blunt", 5);
            Assert.That(IsIn(ant, burrow), Is.True, "a tap opened it.");

            var blast = new BeforeExplodeEvent(new DamageSpecifier(), string.Empty, new List<EntityUid>());
            SEntMan.EventBus.RaiseLocalEvent(burrow, ref blast);
            Assert.That(blast.Contents, Does.Contain(ant), "it is a bomb shelter.");

            SEntMan.System<DamageableSystem>().TryChangeDamage(burrow, Spec("Blunt", 30), ignoreResistances: true, origin: ant);
            Assert.That(IsIn(ant, burrow), Is.True, "the digger knocked its way out at once.");

            Hurt(burrow, "Blunt", 12);
            Assert.That(Parent(ant), Is.EqualTo(map), "it held against a hard blow.");
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(burrow), Is.False));
    }

    [Test]
    public async Task ShovelOpensItInFiveSeconds()
    {
        var map = await VulpkaninCacheTest.SetupGround(Pair, lasts: true);
        var (ant, burrow) = await DigAndEnter(map);

        await Server.WaitAssertion(() =>
        {
            var human = SEntMan.SpawnAttachedTo("MobHuman", VulpkaninCacheTest.At(map, Spot + new Vector2i(1, 0)));
            var shovel = SEntMan.SpawnAttachedTo("Shovel", VulpkaninCacheTest.At(map, Spot));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(human, shovel, checkActionBlocker: false), Is.True);
            SEntMan.EventBus.RaiseLocalEvent(burrow, new InteractUsingEvent(human, shovel, burrow, VulpkaninCacheTest.At(map, Spot)));
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() => Assert.That(IsIn(ant, burrow), Is.True, "it opened too soon."));
        await RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(burrow), Is.False, "the shovel didn't open it.");
            Assert.That(Parent(ant), Is.EqualTo(map));
        });
    }

    /// <summary>Deleting the burrow, or landing a ship on it, takes nobody along and puts nobody aboard.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task NobodyGoesWithIt(bool hull)
    {
        var map = await VulpkaninCacheTest.SetupGround(Pair, lasts: true);
        var (ant, burrow) = await DigAndEnter(map);
        var area = new Box2(3f, 3f, 6f, 6f);

        await Server.WaitAssertion(() =>
        {
            if (hull)
            {
                var landed = new ShuttleFlattenEvent(map, new List<Box2> { area });
                SEntMan.EventBus.RaiseEvent(EventSource.Local, ref landed);
            }
            else
            {
                SEntMan.DeleteEntity(burrow);
            }

            Assert.That(SEntMan.EntityExists(ant), Is.True, "the digger was deleted with it.");
            Assert.That(Parent(ant), Is.EqualTo(map));
            if (hull)
                Assert.That(area.Contains(Transforms.GetWorldPosition(ant)), Is.False, "it came out inside the ship.");
        });
    }

    private async Task<(EntityUid Ant, EntityUid Burrow)> DigAndEnter(EntityUid map)
    {
        EntityUid ant = default;
        await Server.WaitPost(() => ant = SEntMan.SpawnAttachedTo(Digger, VulpkaninCacheTest.At(map, Spot)));
        await RunSeconds(0.5f);
        var burrow = await Dig(ant);
        await ClimbIn(burrow, ant);
        await Server.WaitAssertion(() => Assert.That(IsIn(ant, burrow), Is.True, "Precondition: the digger didn't get in."));
        return (ant, burrow);
    }

    private async Task<EntityUid> Dig(EntityUid ant)
    {
        await Server.WaitAssertion(() => Assert.That(Burrows.TryDig(DiggerOf(ant)), Is.True, "it wouldn't dig."));
        await RunSeconds(1.5f);

        EntityUid burrow = default;
        await Server.WaitAssertion(() =>
        {
            burrow = DiggerOf(ant).Comp.Own ?? default;
            Assert.That(SEntMan.HasComponent<WGBurrowComponent>(burrow), Is.True, "nothing was dug.");
        });
        return burrow;
    }

    private async Task ClimbIn(EntityUid burrow, EntityUid user)
    {
        await Server.WaitAssertion(() => Assert.That(Burrows.TryClimbIn(BurrowOf(burrow), user), Is.True));
        await RunSeconds(2.5f);
    }

    private bool IsIn(EntityUid body, EntityUid burrow)
    {
        return Parent(body) == burrow && SEntMan.System<SharedContainerSystem>().IsEntityInContainer(body);
    }

    private bool Refused(EntityUid action, EntityUid user)
    {
        var attempt = new ActionAttemptEvent(user);
        SEntMan.EventBus.RaiseLocalEvent(action, ref attempt);
        return attempt.Cancelled;
    }

    private Vector2i TileOf(EntityUid uid)
    {
        return Transforms.GetWorldPosition(uid).Floored();
    }

    private EntityUid Parent(EntityUid uid)
    {
        return SEntMan.GetComponent<TransformComponent>(uid).ParentUid;
    }

    private Entity<WGBurrowDiggerComponent> DiggerOf(EntityUid uid)
    {
        return (uid, SEntMan.GetComponent<WGBurrowDiggerComponent>(uid));
    }

    private Entity<WGBurrowComponent> BurrowOf(EntityUid uid)
    {
        return (uid, SEntMan.GetComponent<WGBurrowComponent>(uid));
    }
}
