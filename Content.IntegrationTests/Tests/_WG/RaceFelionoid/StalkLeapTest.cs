#nullable enable
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceFelionoid;
using Content.Server._WG.RaceFelionoid.Leap;
using Content.Shared._WG.RaceFelionoid.Leap;
using Content.Shared._WG.RMCCore.StatusEffect;
using Content.Shared.ActionBlocker;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Actions;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceFelionoid;

/// <summary>
/// A stalk is shown before the leap, a leap pins whoever stands still for two seconds and no longer, a step aside makes it
/// miss, and nothing solid lets it by.
/// </summary>
[TestFixture]
[TestOf(typeof(WGLeapSystem))]
public sealed class StalkLeapTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobReindeerDoe
  id: WGFelionoidTestDeer
  components:
  - type: HTN
    rootTask:
      task: IdleCompound

- type: entity
  id: WGFelionoidTestLamp
  components:
  - type: PointLight
    radius: 5
    energy: 5
";

    /// <summary>Someone who stays put is held down for two seconds, and is safe for thirty.</summary>
    [Test]
    public async Task PinsWhoeverStandsStill()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FelionoidTestKit.Deck(pair);
        var (cat, prey) = await Pair(pair, map, FelionoidTestKit.Human, 5);
        var leaps = server.System<WGLeapSystem>();

        await server.WaitAssertion(() =>
        {
            Assert.That(leaps.TryUse(Cat(entMan, cat), prey), Is.False, "leapt without crouching first");
            Assert.That(entMan.TryGetComponent<WGStalkingComponent>(cat, out var stalking), Is.True);
            Assert.That(stalking!.Warned, Does.Contain(prey), "the prey was looking and wasn't told");
            Assert.That(leaps.TryUse(Cat(entMan, cat), prey), Is.False, "leapt before the crouch was over");
            Assert.That(entMan.HasComponent<WGLeapingComponent>(cat), Is.False);
        });
        await pair.RunSeconds(2.2f);

        FixedPoint2 hurt = default;
        await server.WaitAssertion(() =>
        {
            hurt = entMan.GetComponent<DamageableComponent>(prey).TotalDamage;
            Assert.That(leaps.TryUse(Cat(entMan, cat), prey), Is.True);
            Assert.That(entMan.GetComponent<StaminaComponent>(cat).StaminaDamage, Is.EqualTo(40f).Within(2f));
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            var pinned = entMan.GetComponent<WGPinnedComponent>(prey);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGLeapingComponent>(cat), Is.False, "never came down");
                Assert.That(pinned.Held, Is.True);
                Assert.That(entMan.HasComponent<StunnedComponent>(prey), Is.True);
                Assert.That(server.System<ActionBlockerSystem>().CanSpeak(prey), Is.True, "can't call for help");
                Assert.That(server.System<ActionBlockerSystem>().CanAttack(cat, prey), Is.False, "claws someone it holds down");
                Assert.That(entMan.GetComponent<DamageableComponent>(prey).TotalDamage, Is.EqualTo(hurt), "the leap hurt");
                Assert.That(entMan.HasComponent<KnockedDownComponent>(cat), Is.False);
            });
        });
        await pair.RunSeconds(1.8f);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<WGPinnedComponent>(prey).Held, Is.False, "held for longer than two seconds");
                Assert.That(entMan.HasComponent<StunnedComponent>(prey), Is.False);
                Assert.That(entMan.HasComponent<WGPinningComponent>(cat), Is.False);
            });

            var other = Place(entMan, map, 6);
            // Up again, but not to be pinned by anyone.
            entMan.RemoveComponent<KnockedDownComponent>(prey);
            server.System<StandingStateSystem>().Stand(prey, force: true);
            Assert.That(leaps.WhyNotPrey(Cat(entMan, other), prey), Is.EqualTo("wg-felionoid-leap-again"));

            var action = server.ProtoMan.Index<EntityPrototype>("WGActionStalkLeap");
            Assert.That(action.TryComp<EntityTargetActionComponent>(out var target, entMan.ComponentFactory), Is.True);
            Assert.That(target?.UseDelay, Is.EqualTo(TimeSpan.FromSeconds(30)));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A step aside while the cat is in the air, and it lands on its face.</summary>
    [Test]
    public async Task MissesWhoeverStepsAside()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FelionoidTestKit.Deck(pair);
        var (cat, prey) = await Pair(pair, map, FelionoidTestKit.Human, 5);
        await Leap(pair, cat, prey);

        await server.WaitPost(() => entMan.System<SharedTransformSystem>()
            .SetCoordinates(prey, new EntityCoordinates(map.Grid.Owner, 5.5f, 3.5f)));
        await pair.RunTicksSync(25);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGLeapingComponent>(cat), Is.False);
                Assert.That(entMan.HasComponent<WGPinnedComponent>(prey), Is.False);
                Assert.That(entMan.HasComponent<StunnedComponent>(prey), Is.False);
                Assert.That(entMan.HasComponent<KnockedDownComponent>(cat), Is.True, "a miss should cost the cat its footing");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A knockdown of the cat lets the prey go at once.</summary>
    [Test]
    public async Task LetsGoWhenTheCatIsKnockedOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FelionoidTestKit.Deck(pair);
        var (cat, prey) = await Pair(pair, map, FelionoidTestKit.Human, 5);
        await Leap(pair, cat, prey);
        await pair.RunTicksSync(20);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGPinnedComponent>(prey).Held, Is.True);
            server.System<SharedStunSystem>().TryKnockdown(cat, TimeSpan.FromSeconds(3), true);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGPinnedComponent>(prey).Held, Is.False);
            Assert.That(entMan.HasComponent<StunnedComponent>(prey), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A real shove from someone else ends the pin, won or lost, and so does a real hit of 5 damage. A scratch doesn't.
    /// </summary>
    [TestCase("shove", true)]
    [TestCase("hit", true)]
    [TestCase("scratch", false)]
    public async Task LetsGoWhenOthersStepIn(string how, bool freed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FelionoidTestKit.Deck(pair);
        var (cat, prey) = await Pair(pair, map, FelionoidTestKit.Human, 5);
        EntityUid friend = default;
        await server.WaitPost(() =>
        {
            friend = FelionoidTestKit.PlaceBody(entMan, map, FelionoidTestKit.Human, 5, 1);
            server.System<SharedCombatModeSystem>().SetInCombatMode(friend, true);
        });
        await Leap(pair, cat, prey);
        await pair.RunTicksSync(15);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGPinnedComponent>(prey).Held, Is.True);
            if (how == "shove")
            {
                var fists = entMan.GetComponent<MeleeWeaponComponent>(friend);
                Assert.That(server.System<SharedMeleeWeaponSystem>().AttemptDisarmAttack(friend, friend, fists, cat), Is.True);
            }
            else
            {
                var hit = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), how == "hit" ? 6 : 2);
                server.System<DamageableSystem>().TryChangeDamage(cat, hit, ignoreResistances: true, origin: friend,
                    targetPart: TargetBodyPart.Torso);
            }

            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<WGPinnedComponent>(prey).Held, Is.EqualTo(!freed));
                Assert.That(entMan.HasComponent<WGPinningComponent>(cat), Is.EqualTo(!freed));
                Assert.That(entMan.HasComponent<StunnedComponent>(prey), Is.EqualTo(!freed));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The cat gets its hands back when its prey is deleted or put away on a paused map in the middle of a pin.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task HandsAreFreeWhenThePreyIsGone(bool deleted)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FelionoidTestKit.Deck(pair);
        var (cat, prey) = await Pair(pair, map, FelionoidTestKit.Human, 5);
        await Leap(pair, cat, prey);
        await pair.RunTicksSync(15);

        EntityUid storage = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<ActionBlockerSystem>().CanAttack(cat), Is.False, "Precondition: the cat holds nobody.");
            if (deleted)
            {
                entMan.DeleteEntity(prey);
                return;
            }

            storage = server.System<SharedMapSystem>().CreateMap(out var id);
            server.System<SharedMapSystem>().SetPaused(id, true);
            entMan.System<SharedTransformSystem>().SetCoordinates(prey, new EntityCoordinates(storage, 0f, 0f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGPinningComponent>(cat), Is.False);
                Assert.That(server.System<ActionBlockerSystem>().CanAttack(cat), Is.True);
                Assert.That(server.System<WGLeapSystem>().WhyNot(Cat(entMan, cat)), Is.Null, "can never leap again");
            });

            if (!deleted)
                entMan.DeleteEntity(storage);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Someone who shakes off stuns sooner is free sooner, and so are the cat's hands.</summary>
    [Test]
    public async Task StunResistanceShortensThePin()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FelionoidTestKit.Deck(pair);
        var (cat, prey) = await Pair(pair, map, FelionoidTestKit.Human, 5);
        // A stun lasts two thirds as long: 1.33 seconds of the 2.
        await server.WaitPost(() => entMan.AddComponent<RMCStunResistanceComponent>(prey));
        await Leap(pair, cat, prey);
        await pair.RunSeconds(0.8f);
        await server.WaitAssertion(() => Assert.That(entMan.GetComponent<WGPinnedComponent>(prey).Held, Is.True));
        await pair.RunSeconds(1.1f);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<WGPinnedComponent>(prey).Held, Is.False);
                Assert.That(entMan.HasComponent<StunnedComponent>(prey), Is.False);
                Assert.That(entMan.HasComponent<WGPinningComponent>(cat), Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>What can be seen through or over still stops a leap, and what can't be seen past stops the stalk.</summary>
    [TestCase("Window", true)]
    [TestCase("Table", true)]
    [TestCase("Railing", true)]
    [TestCase("CMBarricadeMetal", true)]
    [TestCase("WallSolid", false)]
    [TestCase("Airlock", false)]
    public async Task StopsAtSolidThings(string obstacle, bool seen)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FelionoidTestKit.Deck(pair);
        var (cat, prey) = await Pair(pair, map, FelionoidTestKit.Human, 5);
        await server.WaitPost(() =>
        {
            var piece = FelionoidTestKit.Place(entMan, map, obstacle, 4, 2);
            // These take up one side of their tile, so they are turned across the way.
            if (obstacle is "Railing" or "CMBarricadeMetal")
                entMan.System<SharedTransformSystem>().SetLocalRotation(piece, Angle.FromDegrees(-90));
        });
        await pair.RunTicksSync(5);

        var leaps = server.System<WGLeapSystem>();
        await server.WaitAssertion(() =>
        {
            leaps.TryUse(Cat(entMan, cat), prey);
            Assert.That(entMan.HasComponent<WGStalkingComponent>(cat), Is.EqualTo(seen));
        });
        await pair.RunSeconds(2.2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(leaps.TryUse(Cat(entMan, cat), prey), Is.False);
            Assert.That(entMan.HasComponent<WGLeapingComponent>(cat), Is.False);
            Assert.That(entMan.GetComponent<StaminaComponent>(cat).StaminaDamage, Is.Zero, "paid for a leap it didn't make");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>In the dark, someone with their back turned isn't told until they look round.</summary>
    [Test]
    public async Task HidesOnlyBehindABackInTheDark()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FelionoidTestKit.Deck(pair);
        var (cat, prey) = await Pair(pair, map, FelionoidTestKit.Human, 5);
        var transform = server.System<SharedTransformSystem>();
        await server.WaitAssertion(() =>
        {
            transform.SetLocalRotation(prey, Direction.East.ToAngle());
            server.System<WGLeapSystem>().TryUse(Cat(entMan, cat), prey);
            Assert.That(entMan.GetComponent<WGStalkingComponent>(cat).Warned, Does.Not.Contain(prey));
            transform.SetLocalRotation(prey, Direction.West.ToAngle());
        });
        await pair.RunSeconds(0.8f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGStalkingComponent>(cat).Warned, Does.Contain(prey));
            transform.SetLocalRotation(prey, Direction.East.ToAngle());

            // With a light on it, a turned back is no help.
            entMan.RemoveComponent<WGStalkingComponent>(cat);
            FelionoidTestKit.Place(entMan, map, "WGFelionoidTestLamp", 2, 3);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            server.System<WGLeapSystem>().TryStalk(Cat(entMan, cat), prey);
            Assert.That(entMan.GetComponent<WGStalkingComponent>(cat).Warned, Does.Contain(prey));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RefusesWithReasons()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FelionoidTestKit.Deck(pair);
        var (cat, prey) = await Pair(pair, map, "WGFelionoidTestDeer", 5);

        await server.WaitAssertion(() =>
        {
            var leaps = server.System<WGLeapSystem>();
            Assert.That(leaps.WhyNot(Cat(entMan, cat)), Is.Null);
            Assert.That(leaps.WhyNotPrey(Cat(entMan, cat), prey), Is.Null, "a deer should be fair game");

            var wolf = FelionoidTestKit.Place(entMan, map, "WGGameWolf", 6, 1);
            Assert.That(leaps.WhyNotPrey(Cat(entMan, cat), wolf), Is.Null, "a wolf should be fair game");
            entMan.DeleteEntity(wolf);

            foreach (var big in new[] { "WGGameDirebear", "CMXenoDrone" })
            {
                var beast = FelionoidTestKit.Place(entMan, map, big, 6, 1);
                Assert.That(leaps.WhyNotPrey(Cat(entMan, cat), beast), Is.EqualTo("wg-felionoid-leap-big"), big);
                entMan.DeleteEntity(beast);
            }

            var ian = FelionoidTestKit.Place(entMan, map, "MobCorgiIan", 6, 3);
            Assert.That(server.System<WGPreySystem>().IsPet(ian), Is.True);
            Assert.That(leaps.WhyNotPrey(Cat(entMan, cat), ian), Is.EqualTo("wg-felionoid-leap-pet"));
            entMan.DeleteEntity(ian);

            var hands = server.System<SharedHandsSystem>();
            var crowbar = FelionoidTestKit.Place(entMan, map, "Crowbar", 2, 2);
            Assert.That(hands.TryPickupAnyHand(cat, crowbar), Is.True);
            Assert.That(leaps.WhyNot(Cat(entMan, cat)), Is.EqualTo("wg-felionoid-leap-hands"));
            entMan.DeleteEntity(crowbar);

            var inventory = server.System<InventorySystem>();
            var suit = FelionoidTestKit.Place(entMan, map, "ClothingOuterHardsuitBasic", 2, 2);
            Assert.That(inventory.TryEquip(cat, suit, "outerClothing", silent: true, force: true), Is.True);
            Assert.That(leaps.WhyNot(Cat(entMan, cat)), Is.EqualTo("wg-felionoid-leap-suit"));
            entMan.DeleteEntity(suit);

            var shoes = FelionoidTestKit.Place(entMan, map, "ClothingShoesColorBlack", 2, 2);
            Assert.That(inventory.TryEquip(cat, shoes, "shoes", silent: true, force: true), Is.True);
            Assert.That(leaps.WhyNot(Cat(entMan, cat)), Is.EqualTo("wg-felionoid-leap-shoes"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Crouches, waits out the two seconds and leaps.</summary>
    private static async Task Leap(TestPair pair, EntityUid cat, EntityUid prey)
    {
        var server = pair.Server;
        await server.WaitPost(() => server.System<WGLeapSystem>().TryUse(Cat(server.EntMan, cat), prey));
        await pair.RunSeconds(2.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGLeapSystem>().TryUse(Cat(server.EntMan, cat), prey), Is.True);
        });
        await pair.RunTicksSync(2);
    }

    /// <summary>A cat in the third tile of the middle row and its prey further along it, face to face.</summary>
    private static async Task<(EntityUid Cat, EntityUid Prey)> Pair(TestPair pair, TestMapData map, string prototype, int x)
    {
        EntityUid cat = default, prey = default;
        var entMan = pair.Server.EntMan;
        await pair.Server.WaitPost(() =>
        {
            cat = Place(entMan, map, 2);
            prey = FelionoidTestKit.PlaceBody(entMan, map, prototype, x, 2);
            entMan.System<SharedTransformSystem>().SetLocalRotation(prey, Direction.West.ToAngle());
        });
        await pair.RunTicksSync(5);
        return (cat, prey);
    }

    private static EntityUid Place(IEntityManager entMan, TestMapData map, int x)
    {
        var cat = FelionoidTestKit.PlaceBody(entMan, map, FelionoidTestKit.Felionoid, x, 2);
        entMan.System<SharedTransformSystem>().SetLocalRotation(cat, Direction.East.ToAngle());
        return cat;
    }

    private static Entity<WGStalkerComponent> Cat(IEntityManager entMan, EntityUid uid)
    {
        return (uid, entMan.GetComponent<WGStalkerComponent>(uid));
    }
}
