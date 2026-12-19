#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.ShipAccess;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.ShipAccess;
using Content.Server._WG.Wolfmed.Body;
using Content.Server.Storage.EntitySystems;
using Content.Server.Zombies;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._WG.RMCCore.Stun;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.Xenonids.Acid;
using Content.Shared._WG.Xenonids.Construction.Nest;
using Content.Shared._WG.Xenonids.Parasite;
using Content.Shared.Access.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.StepTrigger.Systems;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Hitscan.Events;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Bug reports from the 2026-12-18 feedback export: bodies, medicine and xenos.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1218BodiesTest : WolfmedGameTest
{
    /// <summary>#2209: a body without its eyes stays blind after a knockout lifts the blindness, until they are back.</summary>
    [Test]
    public async Task LostEyesStayBlindTest()
    {
        var map = await CreateTestMap();
        EntityUid human = default, head = default, eyes = default;

        bool Blind() => SEntMan.HasComponent<TemporaryBlindnessComponent>(human);

        await Server.WaitAssertion(() =>
        {
            human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var bodies = SEntMan.System<SharedBodySystem>();
            head = bodies.GetBodyChildrenOfType(human, BodyPartType.Head).Single().Id;
            eyes = bodies.GetPartOrgans(head).Single(organ => SEntMan.HasComponent<EyesComponent>(organ.Id)).Id;
            Assert.That(Blind(), Is.False, "The human spawned blind.");

            Assert.That(bodies.RemoveOrgan(eyes));
            Assert.That(Blind(), "Taking the eyes out didn't blind.");
            // What waking from a knockout does.
            SEntMan.RemoveComponent<TemporaryBlindnessComponent>(human);
        });
        await RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Blind(), "A human without eyes sees again after a knockout.");
            Assert.That(SEntMan.System<SharedBodySystem>().InsertOrgan(head, eyes, WolfmedSenseOrganSystem.EyesSlot));
        });
        await RunSeconds(1.5f);

        await Server.WaitAssertion(() => Assert.That(Blind(), Is.False, "The eyes didn't bring the sight back."));
    }

    /// <summary>#2209: species with an eye slot and nothing in it were never blind.</summary>
    [TestCase("MobSlimePerson")]
    [TestCase("MobDiona")]
    public async Task EyelessSpeciesSeeTest(string species)
    {
        var map = await CreateTestMap();
        EntityUid mob = default;
        await Server.WaitPost(() => mob = SEntMan.SpawnAttachedTo(species, map.GridCoords));
        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<TemporaryBlindnessComponent>(mob), Is.False, $"{species} spawned blind."));
    }

    /// <summary>#2275: a host whose nest is destroyed is set down once, beside the wall, and can walk.</summary>
    [Test]
    public async Task FreedHostCanWalkTest()
    {
        var map = await CreateTestMap();
        EntityUid human = default, wall = default, nest = default;

        await Server.WaitAssertion(() =>
        {
            (human, wall, nest) = SpawnNested(map.GridCoords);
            Assert.That(SEntMan.System<ActionBlockerSystem>().CanMove(human), Is.False, "A nested host can walk.");
            SEntMan.DeleteEntity(nest);
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<XenoNestedComponent>(human), Is.False, "The host is still nested.");
            Assert.That(SEntMan.GetComponent<XenoNestSurfaceComponent>(wall).Nests, Is.Empty, "The wall still holds the nest.");
            Assert.That(SEntMan.System<ActionBlockerSystem>().CanMove(human), "The freed host can't walk.");

            var transform = SEntMan.System<SharedTransformSystem>();
            var distance = (transform.GetWorldPosition(human) - transform.GetWorldPosition(wall)).Length();
            Assert.That(distance, Is.EqualTo(1.02f).Within(0.1f), "The freed host was moved more than once.");
        });
    }

    /// <summary>#2321, #2322, #2324: a host put in a body bag is free of its nest, stays in the bag, and walks once out of it.</summary>
    [Test]
    public async Task BaggedHostLeavesNestTest()
    {
        var map = await CreateTestMap();
        EntityUid human = default, wall = default, nest = default, bag = default;

        await Server.WaitAssertion(() =>
        {
            (human, wall, nest) = SpawnNested(map.GridCoords);
            bag = SEntMan.SpawnAttachedTo("BodyBag", map.GridCoords);
            Assert.That(SEntMan.System<EntityStorageSystem>().Insert(human, bag), "The host didn't go in the bag.");
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(SEntMan.HasComponent<XenoNestedComponent>(human), Is.False, "The bagged host is still nested.");
            Assert.That(SEntMan.Deleted(nest), "The empty nest is still there.");
            Assert.That(SEntMan.GetComponent<XenoNestSurfaceComponent>(wall).Nests, Is.Empty, "The wall still holds the nest.");
            Assert.That(containers.TryGetContainingContainer((human, null), out var inside) && inside.Owner == bag,
                "Freeing the host pulled it out of the bag.");

            Assert.That(containers.Remove(human, inside!));
            Assert.That(SEntMan.System<ActionBlockerSystem>().UpdateCanMove(human), "The host can't walk out of the bag.");
        });
    }

    /// <summary>#2297: a resin door on a locked ship still opens for a xeno, and not for a human.</summary>
    [Test]
    public async Task ResinDoorIgnoresShipLockTest()
    {
        var map = await CreateTestMap();
        EntityUid door = default, airlock = default, drone = default, human = default;

        await Server.WaitPost(() =>
        {
            door = SEntMan.SpawnAttachedTo("DoorXenoResin", map.GridCoords);
            airlock = SEntMan.SpawnAttachedTo("AirlockShuttle", map.GridCoords);
            drone = SEntMan.SpawnAttachedTo("CMXenoDrone", map.GridCoords);
            human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var ship = map.Grid.Owner;
            SEntMan.System<WGShipAccessServerSystem>().SetLocked((ship, SEntMan.EnsureComponent<WGShipAccessComponent>(ship)), true);
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var readers = SEntMan.System<AccessReaderSystem>();
            Assert.That(ShipAccessTest.ReaderLocked(SEntMan, airlock), "The ship isn't locked.");
            Assert.That(ShipAccessTest.ReaderLocked(SEntMan, door), Is.False, "The ship locked a resin door.");
            Assert.That(readers.IsAllowed(drone, door), "A drone can't open a resin door on a locked ship.");
            Assert.That(readers.IsAllowed(human, door), Is.False, "A human opens a resin door.");
        });
    }

    /// <summary>#2310: a xeno's knockback throws people, who have no RMC size, but not big xenos or furniture.</summary>
    [TestCase("MobHuman", true)]
    [TestCase("CMXenoDrone", true)]
    [TestCase("CMXenoQueen", false)]
    [TestCase("Table", false)]
    public async Task KnockBackThrowsPeopleTest(string target, bool thrown)
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo(target, map.GridCoords);
            var origin = SEntMan.System<SharedTransformSystem>().ToMapCoordinates(map.GridCoords.Offset(new Vector2(-1f, 0f)));
            SEntMan.System<RMCSizeStunSystem>().KnockBack(uid, origin, 2f, 2f, 10f);
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(uid), Is.EqualTo(thrown));
        });
    }

    /// <summary>#2320, #2323: acid can't melt a nuke.</summary>
    [TestCase("NuclearBomb")]
    [TestCase("NuclearBombUnanchored")]
    [TestCase("NuclearBombHyperwar")]
    public async Task NukeResistsAcidTest(string nuke)
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo(nuke, map.GridCoords);
            Assert.That(SEntMan.System<SharedXenoAcidSystem>().TryGetCorrodible(uid, out _), Is.False, $"Acid melts {nuke}.");
        });
    }

    /// <summary>#2369: a zombie is no host for a parasite, and an egg stays shut for it.</summary>
    [Test]
    public async Task ZombieIsNoHostTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var zombie = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var egg = SEntMan.SpawnAttachedTo("WGXenoEggWild", map.GridCoords);
            var parasite = SEntMan.SpawnAttachedTo("CMXenoParasite", map.GridCoords);
            SEntMan.System<ZombieSystem>().ZombifyEntity(zombie);

            bool Opens(EntityUid tripper)
            {
                var ev = new StepTriggerAttemptEvent { Source = egg, Tripper = tripper };
                SEntMan.EventBus.RaiseLocalEvent(egg, ref ev);
                return ev.Continue;
            }

            Assert.That(Opens(human), "An egg ignores a human.");
            Assert.That(Opens(zombie), Is.False, "An egg opens for a zombie.");

            var hugger = (parasite, SEntMan.GetComponent<XenoParasiteComponent>(parasite));
            Assert.That(SEntMan.System<SharedXenoParasiteSystem>().Infect(hugger, zombie, false, true), Is.False, "A parasite infects a zombie.");
        });
    }

    /// <summary>#2216: a laser aimed at a hive core or a grown egg hits it.</summary>
    [TestCase("HiveCoreXeno")]
    [TestCase("WGXenoEggWild")]
    public async Task LaserHitsHiveTest(string target)
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            SEntMan.System<SharedMapSystem>().SetTile(map.Grid, new Vector2i(3, 0), map.Tile.Tile);
            var shooter = SEntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var uid = SEntMan.SpawnAttachedTo(target, new EntityCoordinates(map.Grid, 3.5f, 0.5f));
            var beam = SEntMan.SpawnAttachedTo("RedHeavyLaser", map.GridCoords);

            var ev = new HitscanTraceEvent
            {
                FromCoordinates = SEntMan.GetComponent<TransformComponent>(shooter).Coordinates,
                ShotDirection = Vector2.UnitX,
                Gun = beam,
                Shooter = shooter,
                Target = uid,
            };
            SEntMan.EventBus.RaiseLocalEvent(beam, ref ev);

            Assert.That(SEntMan.GetComponent<DamageableComponent>(uid).TotalDamage.Float(), Is.Positive, $"The laser passed through {target}.");
        });
    }

    /// <summary>A human in a nest on a resin wall, put together as the nesting do-after does it.</summary>
    private (EntityUid Human, EntityUid Wall, EntityUid Nest) SpawnNested(EntityCoordinates coords)
    {
        var human = SEntMan.SpawnAttachedTo("MobHuman", coords);
        var wall = SEntMan.SpawnAttachedTo("WallXenoResin", coords);
        var nest = SEntMan.SpawnAttachedTo("XenoNest", new EntityCoordinates(wall, new Vector2(0f, -0.52f)));

        var nestComp = SEntMan.EnsureComponent<XenoNestComponent>(nest);
        var nested = SEntMan.EnsureComponent<XenoNestedComponent>(human);
#pragma warning disable RA0002
        SEntMan.GetComponent<XenoNestSurfaceComponent>(wall).Nests[Direction.South] = nest;
        nestComp.Surface = wall;
        nestComp.Nested = human;
        nested.Nest = nest;
#pragma warning restore RA0002

        SEntMan.System<SharedTransformSystem>().SetCoordinates(human, new EntityCoordinates(nest, Vector2.Zero));
        SEntMan.System<ActionBlockerSystem>().UpdateCanMove(human);
        return (human, wall, nest);
    }
}
