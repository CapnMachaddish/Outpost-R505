#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceDiona;
using Content.Server.Body.Systems;
using Content.Server.Hands.Systems;
using Content.Shared._WG.RaceDiona;
using Content.Shared._WG.SafetyDepositBox;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Stunnable;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>A plucked nymph fetches, clings and comes home, takes no more than it may, and is only ever in one place.</summary>
[TestFixture]
[TestOf(typeof(WGThrownNymphSystem))]
public sealed class ThrowNymphTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobDiona
  id: WGTestDionaThrower
  components:
  - type: WGNymphThrower
    pluckTime: 0.2
    trickWait: 0
    clingTime: 2
";

    /// <summary>A throw across a deck is as long on a ship under way as on one at rest.</summary>
    [TestCase(0f, TestName = "FetchesAndComesHome")]
    [TestCase(20f, TestName = "FetchesOnAShipUnderWay")]
    public async Task Fetches(float speed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (diona, held, nymph) = await Pluck(pair);
        EntityUid pen = default;
        EntityCoordinates home = default;
        var transform = entMan.System<SharedTransformSystem>();
        var start = Vector2.Zero;

        await server.WaitAssertion(() =>
        {
            home = entMan.GetComponent<TransformComponent>(diona).Coordinates;
            if (speed > 0f)
            {
                var physics = entMan.System<SharedPhysicsSystem>();
                physics.SetBodyType(home.EntityId, BodyType.Dynamic);
                physics.SetLinearVelocity(home.EntityId, new Vector2(speed, 0f));
            }

            start = transform.GetWorldPosition(home.EntityId);
            Assert.That(entMan.GetComponent<WGNymphSenderComponent>(diona).Out, Is.EqualTo(nymph), "its stomach is still in there");
            Assert.That(entMan.System<WGThrownNymphSystem>().TryPluck(diona, WGNymphPart.Lungs), Is.False, "plucked a second");

            var there = new EntityCoordinates(home.EntityId, home.X, home.Y + 3f);
            pen = entMan.SpawnAttachedTo("Pen", there);
            Assert.That(entMan.System<HandsSystem>().ThrowHeldItem(diona, there), Is.True);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(held), Is.True, "the thrown thing is still there");
            Assert.That(Vector2.Distance(transform.GetWorldPosition(home.EntityId), start) > 7f, Is.EqualTo(speed > 0f), "the ship did otherwise");
            // It may be home by now. If not, the walk is the pathfinder's business.
            if (!entMan.Deleted(nymph))
                transform.SetCoordinates(nymph, new EntityCoordinates(home.EntityId, home.X, home.Y + 0.8f));
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(nymph), Is.True, "didn't climb back in");
            Assert.That(entMan.GetComponent<WGNymphSenderComponent>(diona).Out, Is.Null);
            Assert.That(entMan.Deleted(pen), Is.False);
            Assert.That(entMan.System<HandsSystem>().IsHolding(diona.Owner, pen), Is.True, "didn't hand it over");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TakesAHatAndNoHelmet()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (diona, held, nymph) = await Pluck(pair);

        await server.WaitAssertion(() =>
        {
            var thrown = entMan.System<WGThrownNymphSystem>();
            var inventory = entMan.System<InventorySystem>();
            var spot = entMan.GetComponent<TransformComponent>(diona).Coordinates;
            Assert.That(entMan.System<SharedContainerSystem>().TryRemoveFromContainer(nymph), Is.True);
            entMan.System<SharedTransformSystem>().SetCoordinates(nymph, spot);

            var human = entMan.SpawnAttachedTo("MobHuman", spot);
            var helmet = entMan.SpawnAttachedTo("ClothingHeadHelmetBasic", spot);
            Assert.That(inventory.TryEquip(human, helmet, "head", silent: true, force: true), Is.True);
            Assert.That(thrown.TryTakeHat(nymph, human, diona), Is.False, "took a helmet");
            Assert.That(inventory.TryGetSlotEntity(human, "head", out var worn) && worn == helmet, Is.True);

            Assert.That(inventory.TryUnequip(human, "head", silent: true, force: true), Is.True);
            var hat = entMan.SpawnAttachedTo("ClothingHeadHatTophat", spot);
            Assert.That(inventory.TryEquip(human, hat, "head", silent: true, force: true), Is.True);
            Assert.That(thrown.TryTakeHat(nymph, human, diona), Is.True);
            Assert.That(inventory.TryGetSlotEntity(human, "head", out _), Is.False);
            Assert.That(entMan.GetComponent<WGNymphLoadComponent>(nymph).Item?.Id, Is.EqualTo("ClothingHeadHatTophat"), "nobody can see the hat");
            entMan.EventBus.RaiseLocalEvent(nymph, new WGNymphDropActionEvent());
            Assert.That(entMan.HasComponent<WGNymphLoadComponent>(nymph), Is.False, "still drawn with a hat it dropped");

            Assert.That(thrown.IsSoftHat(entMan.SpawnAttachedTo("ClothingHeadHatWelding", spot), "Normal"), Is.False);
            entMan.DeleteEntity(held);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>What a throw at a person does: the hat goes home with the nymph, or the nymph stays on the leg.</summary>
    [TestCase(WGNymphOrder.Fetch)]
    [TestCase(WGNymphOrder.Cling)]
    public async Task ThrownAtAPerson(WGNymphOrder order)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var inventory = entMan.System<InventorySystem>();
        var (diona, held, nymph) = await Pluck(pair);
        EntityUid human = default;
        EntityUid hat = default;
        EntityCoordinates home = default;

        await server.WaitAssertion(() =>
        {
            home = entMan.GetComponent<TransformComponent>(diona).Coordinates;
            var there = new EntityCoordinates(home.EntityId, home.X, home.Y + 3f);
            human = entMan.SpawnAttachedTo("MobHuman", there);
            DionaTestKit.Protect(entMan, human);
            entMan.System<SharedGravitySystem>().RefreshWeightless(human);
            hat = entMan.SpawnAttachedTo("ClothingHeadHatTophat", there);
            Assert.That(inventory.TryEquip(human, hat, "head", silent: true, force: true), Is.True);

            entMan.System<WGThrownNymphSystem>().SetOrder((held, entMan.GetComponent<WGHeldNymphComponent>(held)), order);
            Assert.That(entMan.System<HandsSystem>().ThrowHeldItem(diona, there), Is.True);
        });
        await pair.RunSeconds(0.8f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(held), Is.True, "the thrown thing is still there");
            Assert.That(entMan.HasComponent<WGClungToComponent>(human), Is.EqualTo(order == WGNymphOrder.Cling));
            Assert.That(inventory.TryGetSlotEntity(human, "head", out _), Is.EqualTo(order == WGNymphOrder.Cling), "did the other trick");
            if (order == WGNymphOrder.Fetch && !entMan.Deleted(nymph))
                entMan.System<SharedTransformSystem>().SetCoordinates(nymph, new EntityCoordinates(home.EntityId, home.X, home.Y + 0.8f));
        });
        if (order == WGNymphOrder.Fetch)
        {
            await pair.RunSeconds(1);
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.Deleted(nymph), Is.True, "didn't climb back in");
                Assert.That(entMan.System<HandsSystem>().IsHolding(diona.Owner, hat), Is.True, "came back without the hat");
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Its Diona comes apart while somebody has it. It is one of the three then, and has to be out to be gathered.</summary>
    [TestCase(true, TestName = "GetsOutOfABagWhenItsDionaIsGone")]
    [TestCase(false, TestName = "GetsOffALegWhenItsDionaIsGone")]
    public async Task FreeOnceItsDionaIsGone(bool bagged)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (diona, held, nymph) = await Pluck(pair);
        EntityUid human = default;

        await server.WaitAssertion(() =>
        {
            var spot = entMan.GetComponent<TransformComponent>(diona).Coordinates;
            human = entMan.SpawnAttachedTo("MobHuman", spot);
            DionaTestKit.Protect(entMan, human);
            if (bagged)
            {
                var bag = entMan.SpawnAttachedTo("ClothingBackpack", spot);
                Assert.That(entMan.System<SharedStorageSystem>().Insert(bag, held, out _, playSound: false), Is.True);
            }
            else
            {
                Assert.That(entMan.System<WGThrownNymphSystem>().TryCling(nymph, human, diona), Is.True);
            }
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<SharedContainerSystem>().IsEntityInContainer(nymph), Is.True);
            entMan.System<MobStateSystem>().ChangeMobState(diona, MobState.Dead);
            entMan.System<BodySystem>().GibBody(diona, gibOrgans: true);
        });
        await pair.RunSeconds(0.6f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(nymph), Is.False);
            Assert.That(entMan.System<SharedContainerSystem>().IsEntityInContainer(nymph), Is.False, "wrapped for good");
            Assert.That(entMan.GetComponent<WGGestaltNymphComponent>(nymph).Body, Is.EqualTo(diona.Owner), "none of the three");
            Assert.That(entMan.Deleted(held), Is.True);
            Assert.That(entMan.HasComponent<WGClungToComponent>(human), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>No ID card by way of a box, and no nymph into a deposit box by way of a bag.</summary>
    [Test]
    public async Task LooksIntoBags()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var storage = entMan.System<SharedStorageSystem>();
        var (diona, held, _) = await Pluck(pair);

        await server.WaitAssertion(() =>
        {
            var sent = entMan.System<WGSentNymphSystem>();
            var spot = entMan.GetComponent<TransformComponent>(diona).Coordinates;
            var outer = entMan.SpawnAttachedTo("ClothingBackpack", spot);
            var inner = entMan.SpawnAttachedTo("BoxCardboard", spot);
            Assert.That(storage.Insert(outer, inner, out _, playSound: false), Is.True);
            Assert.That(sent.IsSmallAndLoose(outer, "Ginormous"), Is.True);
            Assert.That(storage.Insert(inner, entMan.SpawnAttachedTo("PassengerIDCard", spot), out _, playSound: false), Is.True);
            Assert.That(sent.IsSmallAndLoose(outer, "Ginormous"), Is.False, "fetched a card in a box in a bag");

            var deposit = entMan.SpawnAttachedTo("SafetyDepositBoxLarge", spot);
            Assert.That(storage.CanInsert(deposit, held, out _), Is.False);
            var bag = entMan.SpawnAttachedTo("ClothingBackpack", spot);
            Assert.That(storage.Insert(bag, held, out _, playSound: false), Is.True);
            Assert.That(storage.Insert(deposit, bag, out _, playSound: false), Is.True);
            var refused = new List<EntityUid>();
            entMan.System<SafetyDepositAllowListSystem>().FindRefused(
                (deposit, entMan.GetComponent<StorageComponent>(deposit), entMan.GetComponent<SafetyDepositAllowListComponent>(deposit)),
                refused, new Dictionary<EntityUid, int>());
            Assert.That(refused, Is.EquivalentTo(new[] { held }), "the nymph isn't handed back whole");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ClingsUntilPulledOffOrTired()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var thrown = entMan.System<WGThrownNymphSystem>();
        var (diona, _, nymph) = await Pluck(pair);
        EntityUid human = default;
        EntityUid other = default;
        var speed = 0f;

        await server.WaitAssertion(() =>
        {
            var spot = entMan.GetComponent<TransformComponent>(diona).Coordinates;
            human = entMan.SpawnAttachedTo("MobHuman", spot);
            other = entMan.SpawnAttachedTo("MobHuman", spot);
            DionaTestKit.Protect(entMan, human);
            DionaTestKit.Protect(entMan, other);
            speed = entMan.GetComponent<MovementSpeedModifierComponent>(human).CurrentSprintSpeed;
            Assert.That(thrown.TryCling(nymph, human, diona), Is.True);
            Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(human).CurrentSprintSpeed, Is.EqualTo(speed * 0.75f).Within(0.01f));
            Assert.That(thrown.TryPullOff(other, (human, entMan.GetComponent<WGClungToComponent>(human))), Is.True);
        });
        await pair.RunSeconds(1.3f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGClungToComponent>(human), Is.False, "still on the leg");
            Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(human).CurrentSprintSpeed, Is.EqualTo(speed).Within(0.01f));
            var caught = entMan.System<HandsSystem>().EnumerateHeld(other).Where(item => entMan.HasComponent<WGHeldNymphComponent>(item)).ToList();
            Assert.That(caught, Has.Count.EqualTo(1), "whoever pulled it off has no nymph");
            Assert.That(entMan.GetComponent<WGHeldNymphComponent>(caught[0]).Nymph, Is.EqualTo(nymph));

            // Not the same person again, but someone else is fair game.
            Assert.That(thrown.TryCling(nymph, human, diona), Is.False);
            Assert.That(thrown.TryCling(nymph, other, diona), Is.True);
        });
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGClungToComponent>(other), Is.False, "it never tires");
            Assert.That(entMan.Deleted(other), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever makes an end of a nymph in a bag costs its Diona a stomach.</summary>
    [Test]
    public async Task LosingItInAHandCostsTheSame()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (diona, held, nymph) = await Pluck(pair);

        await server.WaitPost(() => entMan.DeleteEntity(held));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(nymph), Is.True);
            Assert.That(entMan.HasComponent<StunnedComponent>(diona), Is.True);
            Assert.That(entMan.GetComponent<WGNymphSenderComponent>(diona).Regrowing.Keys, Is.EquivalentTo(new[] { WGNymphPart.Stomach }));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A Diona with its stomach in its hand.</summary>
    private static async Task<(Entity<WGNymphThrowerComponent> Diona, EntityUid Held, EntityUid Nymph)> Pluck(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        Entity<WGNymphThrowerComponent> diona = default;
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            DionaTestKit.AddGravity(entMan, map.Grid);

            var body = entMan.SpawnAttachedTo("WGTestDionaThrower", DionaTestKit.At(map.Grid, 3, 1));
            DionaTestKit.Protect(entMan, body);
            entMan.System<SharedGravitySystem>().RefreshWeightless(body);
            diona = (body, entMan.GetComponent<WGNymphThrowerComponent>(body));
            Assert.That(entMan.System<WGThrownNymphSystem>().TryPluck(diona, WGNymphPart.Stomach), Is.True);
        });
        await pair.RunSeconds(0.5f);

        EntityUid held = default;
        EntityUid nymph = default;
        await server.WaitAssertion(() =>
        {
            var items = entMan.System<HandsSystem>().EnumerateHeld(diona).Where(item => entMan.HasComponent<WGHeldNymphComponent>(item)).ToList();
            Assert.That(items, Has.Count.EqualTo(1), "no nymph in its hand");
            held = items[0];
            nymph = entMan.GetComponent<WGHeldNymphComponent>(held).Nymph;
            DionaTestKit.Protect(entMan, nymph);
            Assert.That(entMan.System<SharedContainerSystem>().IsEntityInContainer(nymph), Is.True);
        });
        return (diona, held, nymph);
    }
}