#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceResomi.ShoulderSeat;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.RaceResomi.ShoulderSeat;
using Content.Shared.ActionBlocker;
using Content.Shared._White.Standing;
using Content.Shared.Buckle;
using Content.Shared.Damage;
using Content.Shared.Inventory;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Hitscan.Events;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;

namespace Content.IntegrationTests.Tests._WG.RaceResomi;

/// <summary>A Resomi rides on the shoulder of someone who agreed, can't fight up there, and falls with them.</summary>
[TestFixture]
[TestOf(typeof(WGShoulderPerchSystem))]
public sealed class ShoulderSeatTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestResomiShot
  components:
  - type: Physics
    bodyType: Dynamic
  - type: Fixtures
    fixtures:
      projectile:
        shape:
          !type:PhysShapeCircle
          radius: 0.1
        hard: false
        mask:
        - Impassable
        - BulletImpassable
  - type: Projectile
    damage:
      types:
        Blunt: 1
";

    [TestCase("MobHuman", null, true)]
    [TestCase("MobVulpkanin", null, true)]
    [TestCase("MobHuman", "ClothingHeadHatBeret", true)]
    [TestCase("MobHuman", "ClothingHeadHelmetHardsuitBasic", false)]
    [TestCase("MobFelinid", null, false)]
    [TestCase("MobRodentia", null, false)]
    [TestCase("MobResomi", null, false)]
    public async Task WhoCanCarry(string race, string? hat, bool expected)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ResomiTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var bird = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Resomi, 1, 2);
            var carrier = ResomiTestKit.PlaceBody(entMan, map, race, 2, 2);
            if (hat != null)
            {
                Assert.That(server.System<InventorySystem>()
                    .TryEquip(carrier, ResomiTestKit.Place(entMan, map, hat, 2, 2), "head", silent: true, force: true), Is.True);
            }

            Assert.That(server.System<WGShoulderPerchSystem>().TryAsk(Perch(entMan, bird), carrier), Is.EqualTo(expected));
            Assert.That(server.System<SharedBuckleSystem>().IsBuckled(bird), Is.False, "sat down before anyone agreed");
        });

        await pair.CleanReturnAsync();
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task RidesWithoutFightingAndFallsTogether(bool carrierFalls)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ResomiTestKit.Deck(pair);
        EntityUid bird = default, carrier = default;

        await server.WaitAssertion(() =>
        {
            bird = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Resomi, 1, 2);
            carrier = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Human, 2, 2);
            var other = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Resomi, 2, 3);
            var paper = ResomiTestKit.Place(entMan, map, "Paper", 1, 2);
            var seats = server.System<WGShoulderPerchSystem>();
            var rules = server.System<WGShoulderPerchRulesSystem>();
            var blocker = server.System<ActionBlockerSystem>();

            Assert.That(blocker.CanAttack(bird, other), Is.True, "Precondition: it can't attack at all.");
            Assert.That(blocker.CanThrow(bird, paper), Is.True, "Precondition: it can't throw at all.");
            Sit(entMan, bird, carrier);
            Assert.Multiple(() =>
            {
                Assert.That(rules.IsPerched(bird, out var under) && under == carrier, Is.True);
                Assert.That(blocker.CanAttack(bird, other), Is.False, "fights from up there");
                Assert.That(blocker.CanAttack(bird, other, disarm: true), Is.False, "shoves from up there");
                Assert.That(blocker.CanThrow(bird, paper), Is.False, "throws from up there");
                Assert.That(blocker.CanInteract(bird, paper), Is.True, "can't use its hands");
                Assert.That(blocker.CanAttack(carrier, other), Is.True, "the carrier lost the use of its hands");
                Assert.That(seats.TryAsk(Perch(entMan, other), carrier), Is.False, "a second rider");
                Assert.That(seats.TryAsk(Perch(entMan, other), bird), Is.False, "a rider on a rider");
            });

            // Not aimed at the rider, a shot goes through to the carrier.
            var shot = ResomiTestKit.Place(entMan, map, "WGTestResomiShot", 4, 4);
            Assert.That(Passes(entMan, bird, shot), Is.True, "the rider shields the carrier");
            Assert.That(Passes(entMan, carrier, shot), Is.False);

            server.System<SharedStunSystem>().TryKnockdown(carrierFalls ? carrier : bird, TimeSpan.FromSeconds(5), true);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var standing = server.System<StandingStateSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(server.System<SharedBuckleSystem>().IsBuckled(bird), Is.False);
                Assert.That(entMan.HasComponent<WGShoulderRideComponent>(carrier), Is.False);
                Assert.That(standing.IsDown(bird), Is.True, "the rider kept its feet");
                Assert.That(standing.IsDown(carrier), Is.True, "the carrier kept its feet");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Lying down by choice sets the rider down without a fall.</summary>
    [Test]
    public async Task LyingDownIsGentle()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ResomiTestKit.Deck(pair);
        EntityUid bird = default, carrier = default;

        await server.WaitAssertion(() =>
        {
            bird = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Resomi, 1, 2);
            carrier = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Human, 2, 2);
            Sit(entMan, bird, carrier);
            Assert.That(server.System<SharedLayingDownSystem>().TryLieDown(carrier), Is.True);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(server.System<SharedBuckleSystem>().IsBuckled(bird), Is.False);
                Assert.That(server.System<StandingStateSystem>().IsDown(bird), Is.False, "the rider fell");
                Assert.That(entMan.HasComponent<KnockedDownComponent>(carrier), Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A helmet the carrier puts on during a ride leaves the rider seated.</summary>
    [Test]
    public async Task HelmetGoingUpKeepsTheRider()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ResomiTestKit.Deck(pair);
        EntityUid bird = default, carrier = default;

        await server.WaitAssertion(() =>
        {
            bird = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Resomi, 1, 2);
            carrier = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Human, 2, 2);
            Sit(entMan, bird, carrier);
            var helmet = ResomiTestKit.Place(entMan, map, "ClothingHeadHelmetHardsuitBasic", 2, 2);
            Assert.That(server.System<InventorySystem>().TryEquip(carrier, helmet, "head", silent: true, force: true), Is.True);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(server.System<SharedBuckleSystem>().IsBuckled(bird), Is.True, "the helmet knocked the rider off");
                Assert.That(entMan.HasComponent<WGShoulderRideComponent>(carrier), Is.True);
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A carrier can't climb in alone. Put in by others they go, and the rider stays outside.</summary>
    [Test]
    public async Task RiderStaysOutside()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ResomiTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var bird = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Resomi, 1, 2);
            var carrier = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Human, 2, 2);
            var other = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Human, 3, 2);
            Sit(entMan, bird, carrier);

            var sizes = server.System<SharedCharacterSizeSystem>();
            Assert.That(sizes.MayPutIn(carrier, carrier), Is.False);
            Assert.That(sizes.MayPutIn(other, carrier), Is.True);

            var containers = server.System<SharedContainerSystem>();
            var box = containers.EnsureContainer<Container>(ResomiTestKit.Place(entMan, map, "Table", 5, 2), "resomi-test");
            Assert.That(containers.Insert(carrier, box), Is.True, "a rider keeps the carrier out of things");
            Assert.Multiple(() =>
            {
                Assert.That(server.System<SharedBuckleSystem>().IsBuckled(bird), Is.False);
                Assert.That(entMan.HasComponent<WGShoulderRideComponent>(carrier), Is.False);
                Assert.That(containers.IsEntityOrParentInContainer(bird), Is.False, "the rider went in too");
                Assert.That(entMan.GetComponent<TransformComponent>(bird).LocalPosition.X, Is.EqualTo(2.5f).Within(0.1f));
                Assert.That(entMan.GetComponent<PhysicsComponent>(bird).CanCollide, Is.True, "the rider is left without a body");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A beam passes its shooter's own rider. From others it hits the one it was aimed at, or else the carrier.</summary>
    [TestCase("RedLaser")]
    [TestCase("RedHeavyLaser")]
    public async Task BeamsHitWhoTheyAreMeantFor(string laser)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ResomiTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var bird = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Resomi, 1, 2);
            var carrier = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Human, 2, 2);
            var other = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Human, 6, 2);
            Sit(entMan, bird, carrier);
            float Hurt(EntityUid uid) => entMan.GetComponent<DamageableComponent>(uid).TotalDamage.Float();

            Fire(entMan, laser, carrier, other, Vector2.UnitX);
            Assert.That(Hurt(bird), Is.Zero, "the carrier shot their own rider");
            Assert.That(Hurt(other), Is.Positive, "the beam ended in the rider");

            Fire(entMan, laser, other, bird, -Vector2.UnitX);
            Assert.That(Hurt(bird), Is.Positive, "the carrier covers the rider");
            Assert.That(Hurt(carrier), Is.Zero);

            var before = Hurt(bird);
            Fire(entMan, laser, other, null, -Vector2.UnitX);
            Assert.That(Hurt(carrier), Is.Positive);
            Assert.That(Hurt(bird), Is.EqualTo(before), "a beam that wasn't aimed hit the rider");

            var swept = server.System<SharedMeleeWeaponSystem>().ArcRayCast(entMan.System<SharedTransformSystem>().GetWorldPosition(carrier),
                Vector2.UnitX.ToWorldAngle(), Angle.FromDegrees(60), 1.5f, map.MapId, carrier);
            Assert.That(swept, Does.Not.Contain(bird), "the carrier swings at their own rider");
        });

        await pair.CleanReturnAsync();
    }

    private static void Fire(IEntityManager entMan, string laser, EntityUid shooter, EntityUid? target, Vector2 direction)
    {
        var from = entMan.GetComponent<TransformComponent>(shooter).Coordinates;
        var beam = entMan.SpawnAttachedTo(laser, from);
        var ev = new HitscanTraceEvent
        {
            FromCoordinates = from,
            ShotDirection = direction,
            Gun = beam,
            Shooter = shooter,
            Target = target,
        };
        entMan.EventBus.RaiseLocalEvent(beam, ref ev);
        entMan.DeleteEntity(beam);
    }

    private static void Sit(IEntityManager entMan, EntityUid bird, EntityUid carrier)
    {
        Assert.That(entMan.System<WGShoulderPerchSystem>().TryAsk(Perch(entMan, bird), carrier), Is.True);
        Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(carrier, "WGShoulderSeatAsk"), Is.True);
        Assert.That(entMan.System<SharedBuckleSystem>().IsBuckled(bird), Is.True);
    }

    private static Entity<WGShoulderPerchComponent> Perch(IEntityManager entMan, EntityUid uid)
    {
        return (uid, entMan.GetComponent<WGShoulderPerchComponent>(uid));
    }

    private static bool Passes(IEntityManager entMan, EntityUid body, EntityUid shot)
    {
        var ev = new PreventCollideEvent(body, shot,
            entMan.GetComponent<PhysicsComponent>(body), entMan.GetComponent<PhysicsComponent>(shot),
            entMan.GetComponent<FixturesComponent>(body).Fixtures.Values.First(),
            entMan.GetComponent<FixturesComponent>(shot).Fixtures.Values.First());
        entMan.EventBus.RaiseLocalEvent(body, ref ev);
        return ev.Cancelled;
    }
}
