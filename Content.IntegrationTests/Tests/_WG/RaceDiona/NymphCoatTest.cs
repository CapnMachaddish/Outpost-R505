#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceDiona;
using Content.Server.Body.Systems;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Hands.Systems;
using Content.Server.Mind;
using Content.Shared._WG.RaceDiona;
using Content.Shared.ActionBlocker;
using Content.Shared.Chat;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Ghost;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Strip;
using Content.Shared.Strip.Components;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>Three nymphs make one person of a coat, and whatever ends it, all of them, the coat and the loot are there afterwards.</summary>
[TestFixture]
[TestOf(typeof(WGNymphCoatSystem))]
public sealed class NymphCoatTest
{
    [Test]
    public async Task PassesForAPersonUntilShoved()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = entMan.System<HandsSystem>();
        var (head, others, mind) = await Split(pair);
        var (body, coat) = await Dress(pair, head, mind);
        EntityUid pen = default;

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<WGNymphCoatComponent>(body);
            Assert.That(comp.Nymphs, Is.EquivalentTo(others.Append(head)));
            Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(head), "the mind left its nymph");
            Assert.That(entMan.GetComponent<MetaDataComponent>(body).EntityName, Is.EqualTo("trench coat"), "passes for somebody");
            Assert.That(entMan.System<LanguageSystem>().CanSpeak(body, "TauCetiBasic"), Is.True, "nobody would understand it");
            Assert.That(entMan.System<InventorySystem>().TryGetSlotEntity(body, "outerClothing", out var worn) && worn == coat, Is.True);

            var spot = entMan.GetComponent<TransformComponent>(body).Coordinates;
            pen = entMan.SpawnAttachedTo("Pen", spot);
            Assert.That(hands.TryPickupAnyHand(body, pen), Is.True, "can't use its hand");
            Assert.That(hands.EnumerateHands(body).Count(), Is.EqualTo(1));
            Assert.That(hands.TryDrop(body, pen, checkActionBlocker: false), Is.True);
            var crate = entMan.SpawnAttachedTo("ClothingBackpackDuffel", spot);
            Assert.That(hands.TryPickupAnyHand(body, crate), Is.False, "carries off a bag full");
            entMan.DeleteEntity(crate);
            Assert.That(hands.TryPickupAnyHand(body, pen), Is.True);

            var blocker = entMan.System<ActionBlockerSystem>();
            Assert.That(hands.ThrowHeldItem(body, new EntityCoordinates(spot.EntityId, spot.X, spot.Y + 2f)), Is.False, "threw the pen");
            foreach (var tool in new[] { "Handcuffs", "Syringe", "Implanter" })
            {
                var item = entMan.SpawnAttachedTo(tool, spot);
                Assert.That(blocker.CanUseHeldEntity(body, item), Is.False, $"works a {tool}");
                entMan.DeleteEntity(item);
            }

            Assert.That(blocker.CanUseHeldEntity(body, pen), Is.True, "can't even use a pen");

            // A real shove. Most of them only fail to disarm, and this has to come down all the same.
            var human = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(spot.EntityId, spot.X + 1f, spot.Y));
            DionaTestKit.Protect(entMan, human);
            Assert.That(entMan.System<SharedStrippableSystem>().TryOpenStrippingUi(body, (human, entMan.GetComponent<StrippableComponent>(human)), true), Is.False,
                "goes through pockets");
            entMan.System<SharedCombatModeSystem>().SetInCombatMode(human, true);
            Assert.That(entMan.System<SharedMeleeWeaponSystem>().AttemptDisarmAttack(human, human, entMan.GetComponent<MeleeWeaponComponent>(human), body), Is.True);
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            AssertApart(entMan, body, coat, others.Append(head), mind, head);
            Assert.That(entMan.Deleted(pen), Is.False, "the pen is gone");
            Assert.That(entMan.System<SharedContainerSystem>().IsEntityInContainer(pen), Is.False);
            Assert.That(entMan.HasComponent<StunnedComponent>(head), Is.True, "not dazed");
            entMan.DeleteEntity(mind);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A friend can hand it a pen through the strip menu, and no duffel bag.</summary>
    [Test]
    public async Task IsHandedNothingBig()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = entMan.System<HandsSystem>();
        var (head, _, mind) = await Split(pair);
        var (body, _) = await Dress(pair, head, mind);
        EntityUid human = default;

        async Task<bool> Hand(string prototype)
        {
            EntityUid item = default;
            await server.WaitAssertion(() =>
            {
                item = entMan.SpawnAttachedTo(prototype, entMan.GetComponent<TransformComponent>(human).Coordinates);
                Assert.That(hands.TryPickupAnyHand(human, item), Is.True);
                entMan.EventBus.RaiseLocalEvent(body, new StrippingSlotButtonPressed(WGNymphCoatComponent.Sleeve, true) { Actor = human });
            });
            await pair.RunSeconds(5);

            var taken = false;
            await server.WaitPost(() =>
            {
                taken = hands.IsHolding(body, item);
                entMan.DeleteEntity(item);
            });
            return taken;
        }

        await server.WaitPost(() =>
        {
            // Side by side, so that they don't push each other about.
            var spot = entMan.GetComponent<TransformComponent>(body).Coordinates;
            human = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(spot.EntityId, spot.X + 1f, spot.Y));
            DionaTestKit.Protect(entMan, human);
            entMan.System<SharedGravitySystem>().RefreshWeightless(human);
        });

        Assert.That(await Hand("ClothingBackpackDuffel"), Is.False, "was handed a bag full");
        Assert.That(await Hand("Pen"), Is.True, "can't be handed a pen");
        await server.WaitPost(() => entMan.DeleteEntity(mind));
        await pair.CleanReturnAsync();
    }

    /// <summary>A ghost takes the legs, and is a ghost again once the coat is empty, so the nymph can be gathered.</summary>
    [Test]
    public async Task GhostsLeaveWithTheCoat()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (head, others, mind) = await Split(pair);
        var (body, _) = await Dress(pair, head, mind);
        var guest = await server.AddDummySession();

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<GhostTakeoverAvailableComponent>(others[0]), Is.False, "open to ghosts without being asked");
            entMan.EventBus.RaiseLocalEvent(body, new WGOpenLegsActionEvent());
            Assert.That(others.All(nymph => entMan.HasComponent<GhostTakeoverAvailableComponent>(nymph)), Is.True);

            var take = new TakeGhostRoleEvent(guest);
            entMan.EventBus.RaiseLocalEvent(others[0], ref take);
            Assert.That(take.TookRole, Is.True);
            Assert.That(guest.AttachedEntity, Is.EqualTo(others[0]));
        });
        await pair.RunTicksSync(3);
        await server.WaitPost(() => entMan.EventBus.RaiseLocalEvent(body, new WGLeaveCoatActionEvent()));
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(body), Is.True);
            Assert.That(entMan.HasComponent<GhostComponent>(guest.AttachedEntity), Is.True, "the guest is no ghost");
            foreach (var nymph in others)
            {
                Assert.That(entMan.HasComponent<ActorComponent>(nymph), Is.False);
                Assert.That(entMan.HasComponent<GhostRoleComponent>(nymph), Is.False, "still on offer");
                Assert.That(entMan.GetComponent<MindContainerComponent>(nymph).HasMind, Is.False, "nobody could gather it");
            }

            entMan.DeleteEntity(mind);
        });
        await server.RemoveAllDummySessions();
        await pair.CleanReturnAsync();
    }

    /// <summary>A blow is shared out, and an end that nobody planned for loses nobody.</summary>
    [Test]
    public async Task HitsAndDeletionLoseNobody()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (head, others, mind) = await Split(pair);
        var (body, coat) = await Dress(pair, head, mind);

        await server.WaitPost(() => entMan.DeleteEntity(body));
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() => AssertApart(entMan, body, coat, others.Append(head), mind, head));

        await Gather(pair, head, others);
        (body, coat) = await Dress(pair, head, mind);
        await server.WaitPost(() =>
        {
            var hurt = new DamageSpecifier();
            hurt.DamageDict["Blunt"] = 45;
            entMan.System<DamageableSystem>().TryChangeDamage(body, hurt, ignoreResistances: true);
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            AssertApart(entMan, body, coat, others.Append(head), mind, head);
            foreach (var nymph in others.Append(head))
            {
                Assert.That(entMan.GetComponent<DamageableComponent>(nymph).TotalDamage.Float(), Is.EqualTo(15f).Within(5f));
            }

            entMan.DeleteEntity(mind);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A nymph that somebody plays is asked, can speak from the hem, and stays theirs.</summary>
    [Test]
    public async Task AFriendInTheLegsHasToAgree()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var coats = entMan.System<WGNymphCoatSystem>();
        var (head, others, mind) = await Split(pair);
        EntityUid friend = default;
        EntityUid coat = default;

        await server.WaitAssertion(() =>
        {
            var minds = entMan.System<MindSystem>();
            friend = minds.CreateMind(null, "Friend");
            minds.TransferTo(friend, others[0]);

            var spot = entMan.GetComponent<TransformComponent>(head).Coordinates;
            var wearer = (head, entMan.GetComponent<WGCoatWearerComponent>(head));
            var jacket = entMan.SpawnAttachedTo("ClothingOuterCoatBomber", spot);
            Assert.That(coats.TryWear(wearer, jacket), Is.False, "a jacket hid all three");
            entMan.DeleteEntity(jacket);

            coat = entMan.SpawnAttachedTo("ClothingOuterCoatTrench", spot);
            Assert.That(coats.TryWear(wearer, coat), Is.False, "didn't ask");
            Assert.That(coats.TryWear(wearer, coat), Is.False, "went ahead with one too few");
            Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept((others[0], null), "WGCoatAsk"), Is.True);
        });
        await pair.RunSeconds(5.5f);

        await server.WaitAssertion(() =>
        {
            var body = entMan.GetComponent<MindComponent>(mind).VisitingEntity ?? EntityUid.Invalid;
            Assert.That(entMan.HasComponent<WGNymphCoatComponent>(body), Is.True, "no coat got up");
            Assert.That(entMan.GetComponent<MindComponent>(friend).OwnedEntity, Is.EqualTo(others[0]));
            Assert.That(entMan.System<LanguageSystem>().CanSpeak(others[0], "TauCetiBasic"), Is.True, "can't complain");
            var said = new TransformSpeakerNameEvent(others[0], "a nymph");
            entMan.EventBus.RaiseLocalEvent(others[0], said);
            Assert.That(said.VoiceName, Does.Contain("trench coat"));

            var reform = new WGReformAttemptEvent(TimeSpan.FromSeconds(10));
            entMan.EventBus.RaiseLocalEvent(others[0], ref reform);
            Assert.That(reform.Cancelled, Is.True, "grows a body inside the coat");
            entMan.EventBus.RaiseLocalEvent(others[0], new WGLeaveCoatActionEvent());
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<MindComponent>(friend).OwnedEntity, Is.EqualTo(others[0]), "lost the friend");
            Assert.That(entMan.System<LanguageSystem>().CanSpeak(others[0], "TauCetiBasic"), Is.False, "learned it for good");
            Assert.That(entMan.System<SharedContainerSystem>().IsEntityInContainer(others[0]), Is.False);
            Assert.That(entMan.HasComponent<StunnedComponent>(others[0]), Is.False, "dazed by climbing down");
            entMan.DeleteEntity(friend);
            entMan.DeleteEntity(mind);
        });
        await pair.CleanReturnAsync();
    }

    private static void AssertApart(IEntityManager entMan, EntityUid body, EntityUid coat, IEnumerable<EntityUid> nymphs, EntityUid mind, EntityUid head)
    {
        var containers = entMan.System<SharedContainerSystem>();
        Assert.That(entMan.Deleted(body), Is.True, "the coat still walks");
        Assert.That(entMan.Deleted(coat), Is.False, "the coat is gone");
        Assert.That(containers.IsEntityInContainer(coat), Is.False);
        Assert.That(entMan.HasComponent<WGWornByNymphsComponent>(coat), Is.False, "its pockets stay shut");
        foreach (var nymph in nymphs)
        {
            Assert.That(entMan.Deleted(nymph), Is.False, "a nymph is gone");
            Assert.That(entMan.HasComponent<WGInCoatComponent>(nymph), Is.False);
            Assert.That(containers.IsEntityInContainer(nymph), Is.False);
        }

        Assert.That(entMan.GetComponent<MindComponent>(mind).VisitingEntity, Is.Null);
        Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(head), "the player isn't in the head");
    }

    /// <summary>Gets the three into a trench coat.</summary>
    private static async Task<(EntityUid Body, EntityUid Coat)> Dress(TestPair pair, EntityUid head, EntityUid mind)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        EntityUid coat = default;
        await server.WaitAssertion(() =>
        {
            coat = entMan.SpawnAttachedTo("ClothingOuterCoatTrench", entMan.GetComponent<TransformComponent>(head).Coordinates);
            Assert.That(entMan.System<WGNymphCoatSystem>().TryWear((head, entMan.GetComponent<WGCoatWearerComponent>(head)), coat), Is.True);
        });
        await pair.RunSeconds(5.5f);

        EntityUid body = default;
        await server.WaitAssertion(() =>
        {
            body = entMan.GetComponent<MindComponent>(mind).VisitingEntity ?? EntityUid.Invalid;
            Assert.That(entMan.HasComponent<WGNymphCoatComponent>(body), Is.True, "no coat got up");
        });
        return (body, coat);
    }

    /// <summary>Puts the three side by side and still, with the head in the middle.</summary>
    private static async Task Gather(TestPair pair, EntityUid head, List<EntityUid> others)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        await server.WaitPost(() =>
        {
            var grid = entMan.GetComponent<TransformComponent>(head).GridUid!.Value;
            var x = 2;
            foreach (var nymph in new[] { others[0], head, others[1] })
            {
                entMan.System<SharedTransformSystem>().SetCoordinates(nymph, DionaTestKit.At(grid, x++, 3));
                entMan.System<SharedPhysicsSystem>().SetLinearVelocity(nymph, Vector2.Zero);
            }
        });
        await pair.RunTicksSync(5);
    }

    /// <summary>A Diona with a player in it has died and come apart, and its three nymphs stand side by side.</summary>
    private static async Task<(EntityUid Head, List<EntityUid> Others, EntityUid Mind)> Split(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid mind = default;
        EntityUid diona = default;
        await server.WaitPost(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            DionaTestKit.AddGravity(entMan, map.Grid);

            diona = entMan.SpawnAttachedTo("MobDiona", DionaTestKit.At(map.Grid, 3, 3));
            DionaTestKit.Protect(entMan, diona);
            var minds = entMan.System<MindSystem>();
            mind = minds.CreateMind(server.PlayerMan.Sessions.First().UserId, "Tester");
            minds.TransferTo(mind, diona);
            entMan.System<MobStateSystem>().ChangeMobState(diona, MobState.Dead);
            entMan.System<BodySystem>().GibBody(diona, gibOrgans: true);
        });
        await pair.RunTicksSync(5);

        EntityUid head = default;
        var others = new List<EntityUid>();
        await server.WaitAssertion(() =>
        {
            head = entMan.GetComponent<MindComponent>(mind).OwnedEntity ?? EntityUid.Invalid;
            var query = entMan.EntityQueryEnumerator<WGGestaltNymphComponent>();
            while (query.MoveNext(out var uid, out var gestalt))
            {
                Assert.That(gestalt.Body, Is.EqualTo(diona));
                DionaTestKit.Protect(entMan, uid);
                if (uid != head)
                    others.Add(uid);
            }

            Assert.That(others, Has.Count.EqualTo(2));
            Assert.That(entMan.HasComponent<WGCoatWearerComponent>(head), Is.True);
        });
        await Gather(pair, head, others);
        return (head, others, mind);
    }
}