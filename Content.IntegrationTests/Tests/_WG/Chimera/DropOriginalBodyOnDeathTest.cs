#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Chimera;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Polymorph.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Storage;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Chimera;

/// <summary>
/// A fleshbeast turned from a body drops that body, still dressed, purged and holding the mind, when it dies or is
/// gibbed, and its husk collapses without organs. A cured one drops what it carried instead of deleting it.
/// </summary>
[TestFixture]
[TestOf(typeof(DropOriginalBodyOnDeathSystem))]
public sealed class DropOriginalBodyOnDeathTest
{
    private const string BodyProto = "MobHuman";
    private const string MappedBeastProto = "MobLetoferolHorror";
    private const string Letoferol = "Letoferol";
    private const string NaturalLetoferol = "NaturalLetoferol";
    private const string Piercing = "Piercing";
    private const string PocketedProto = "Pen";
    private const string StoredProto = "Crowbar";

    /// <summary>What the body wears when it turns, by slot.</summary>
    private static readonly (string Slot, string Proto)[] Gear =
    {
        ("jumpsuit", "ClothingUniformJumpsuitColorGrey"),
        ("shoes", "ClothingShoesColorBlack"),
    };

    [TestCase("LetoferolMutationNatural")]
    [TestCase("LetoferolMutation")] // Reverts on death, which the corpse must not do.
    public async Task DeadFleshbeastDropsBody(string polymorph)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.EntMan;
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var damageSys = entMan.System<DamageableSystem>();
        var mobState = entMan.System<MobStateSystem>();

        var body = EntityUid.Invalid;
        var beast = EntityUid.Invalid;
        var mapped = EntityUid.Invalid;
        var mind = EntityUid.Invalid;
        var organs = new List<EntityUid>();

        await server.WaitAssertion(() =>
        {
            (body, beast, mind) = Turn(entMan, map.GridCoords, polymorph);
            organs = Organs(entMan, beast);

            // A fleshbeast that was never a body, like the ghost-role and mapped ones, has nothing to drop.
            mapped = entMan.SpawnAttachedTo(MappedBeastProto, map.GridCoords);

            var lethal = new DamageSpecifier(protoMan.Index<DamageTypePrototype>(Piercing), 1000);
            damageSys.TryChangeDamage(beast, lethal, ignoreResistances: true, canSever: false);
            damageSys.TryChangeDamage(mapped, lethal, ignoreResistances: true, canSever: false);
        });

        // Enough for the polymorph revert check and a metabolism tick that would turn an unpurged body again.
        await pair.RunTicksSync(90);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                // A body that can be turned again, like a medical bounty patient, farmed a harvestable corpse each time.
                Assert.That(entMan.Deleted(beast), Is.True, "The husk should collapse once the body drops out.");
                AssertDeleted(entMan, organs);
                AssertDropped(entMan, map.MapUid, body, mind);
                Assert.That(!entMan.Deleted(mapped) && mobState.IsDead(mapped), Is.True,
                    "A fleshbeast that was never turned should just die.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DroppedBodyCantBeTurnedStraightBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.EntMan;
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var dropSys = entMan.System<DropOriginalBodyOnDeathSystem>();

        var body = EntityUid.Invalid;
        var beast = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            (body, beast, _) = Turn(entMan, map.GridCoords, "LetoferolMutationNatural");
            var lethal = new DamageSpecifier(protoMan.Index<DamageTypePrototype>(Piercing), 1000);
            entMan.System<DamageableSystem>().TryChangeDamage(beast, lethal, ignoreResistances: true, canSever: false);

            Assert.That(entMan.HasComponent<ChimeraTurnCooldownComponent>(body), Is.True,
                "The dropped body got no turn cooldown.");
            Assert.That(dropSys.CanTurn(body), Is.False);

            // What another fleshbeast's claws put in it.
            AddNaturalLetoferol(entMan, body);
        });

        await pair.RunTicksSync(150);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(body).MapUid, Is.EqualTo(map.MapUid),
                "The body was turned again during its cooldown.");

            // Ends the cooldown early.
            entMan.RemoveComponent<ChimeraTurnCooldownComponent>(body);
            Assert.That(dropSys.CanTurn(body), Is.True);
            AddNaturalLetoferol(entMan, body);
        });

        await pair.RunTicksSync(150);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(body).MapUid, Is.Not.EqualTo(map.MapUid),
                "Letoferol didn't turn the body once its cooldown was over.");
        });

        await pair.CleanReturnAsync();
    }

    private static void AddNaturalLetoferol(IEntityManager entMan, EntityUid body)
    {
        var solutionSys = entMan.System<SharedSolutionContainerSystem>();
        Assert.That(solutionSys.TryGetSolution(body, BloodstreamComponent.DefaultChemicalsSolutionName, out var chemicals),
            Is.True);
        solutionSys.TryAddReagent(chemicals!.Value, NaturalLetoferol, 30);
    }

    [Test]
    public async Task GibbedFleshbeastDropsBody()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.EntMan;
        var bodySys = entMan.System<BodySystem>();

        var body = EntityUid.Invalid;
        var beast = EntityUid.Invalid;
        var mind = EntityUid.Invalid;
        var organs = new List<EntityUid>();

        await server.WaitAssertion(() =>
        {
            (body, beast, mind) = Turn(entMan, map.GridCoords, "LetoferolMutationNatural");
            organs = Organs(entMan, beast);

            // Gibbing a living fleshbeast skips its death.
            Assert.That(bodySys.GibBody(beast), Is.Not.Empty, "The fleshbeast didn't gib.");
        });

        await pair.RunTicksSync(90);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(beast), Is.True, "The gibbed fleshbeast should be gone.");
                AssertDeleted(entMan, organs);
                AssertDropped(entMan, map.MapUid, body, mind);
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2682: the mind goes into the brain when the head comes off, and still has to come back.</summary>
    [Test]
    public async Task HeadlessFleshbeastGivesTheMindBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.EntMan;
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var bodySys = entMan.System<BodySystem>();

        var body = EntityUid.Invalid;
        var mind = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            EntityUid beast;
            (body, beast, mind) = Turn(entMan, map.GridCoords, "LetoferolMutationNatural");

            var brain = bodySys.GetBodyOrgans(beast).First(organ => entMan.HasComponent<BrainComponent>(organ.Id)).Id;
            Assert.That(bodySys.RemoveOrgan(brain), Is.True);
            Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(brain),
                "Precondition: the mind goes along with the brain.");

            var lethal = new DamageSpecifier(protoMan.Index<DamageTypePrototype>(Piercing), 1000);
            entMan.System<DamageableSystem>().TryChangeDamage(beast, lethal, ignoreResistances: true, canSever: false);
        });

        await pair.RunTicksSync(90);

        await server.WaitAssertion(() => Assert.Multiple(() => AssertDropped(entMan, map.MapUid, body, mind)));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CuredFleshbeastDropsWhatItCarries()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.EntMan;
        var containerSys = entMan.System<SharedContainerSystem>();

        var body = EntityUid.Invalid;
        var beast = EntityUid.Invalid;
        var pocketed = EntityUid.Invalid;
        var stored = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            (body, beast, _) = Turn(entMan, map.GridCoords, "LetoferolMutationNatural");

            pocketed = entMan.SpawnAttachedTo(PocketedProto, map.GridCoords);
            Assert.That(entMan.System<InventorySystem>().TryEquip(beast, pocketed, "pocket1", true, true), Is.True);
            stored = entMan.SpawnAttachedTo(StoredProto, map.GridCoords);
            Assert.That(containerSys.Insert(stored, entMan.GetComponent<StorageComponent>(beast).Container), Is.True);

            // What Mesotaxinide does to a living fleshbeast.
            Assert.That(entMan.System<PolymorphSystem>().Revert(beast), Is.EqualTo(body));
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(beast), Is.True, "The cured fleshbeast should be gone.");
                AssertWearing(entMan, body, "The cured body didn't get its gear back.");
                Assert.That(entMan.Deleted(pocketed), Is.False, "The fleshbeast's pocketed item was deleted with it.");
                Assert.That(entMan.Deleted(stored), Is.False, "The fleshbeast's stored item was deleted with it.");
                Assert.That(containerSys.IsEntityInContainer(pocketed) || containerSys.IsEntityInContainer(stored),
                    Is.False,
                    "The fleshbeast's items should be on the floor.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 620: what a fleshbeast pocketed falls to the floor when it dies, not locked on the corpse.</summary>
    [Test]
    public async Task DeadFleshbeastDropsWhatItCarries()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.EntMan;
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var containerSys = entMan.System<SharedContainerSystem>();

        var pocketed = EntityUid.Invalid;
        var stored = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            var (_, beast, _) = Turn(entMan, map.GridCoords, "LetoferolMutationNatural");

            pocketed = entMan.SpawnAttachedTo(PocketedProto, map.GridCoords);
            Assert.That(entMan.System<InventorySystem>().TryEquip(beast, pocketed, "pocket1", true, true), Is.True);
            stored = entMan.SpawnAttachedTo(StoredProto, map.GridCoords);
            Assert.That(containerSys.Insert(stored, entMan.GetComponent<StorageComponent>(beast).Container), Is.True);

            var lethal = new DamageSpecifier(protoMan.Index<DamageTypePrototype>(Piercing), 1000);
            entMan.System<DamageableSystem>().TryChangeDamage(beast, lethal, ignoreResistances: true, canSever: false);
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(pocketed) || entMan.Deleted(stored), Is.False);
                Assert.That(containerSys.IsEntityInContainer(pocketed), Is.False, "The pocketed item stayed on the corpse.");
                Assert.That(containerSys.IsEntityInContainer(stored), Is.False, "The stored item stayed on the corpse.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Spawns a dressed body with a mind and both kinds of Letoferol in its blood and stomach, kills it and turns it.
    /// </summary>
    private static (EntityUid Body, EntityUid Beast, EntityUid Mind) Turn(
        IEntityManager entMan,
        EntityCoordinates coords,
        string polymorph)
    {
        var mindSys = entMan.System<SharedMindSystem>();
        var solutionSys = entMan.System<SharedSolutionContainerSystem>();
        var bodySys = entMan.System<BodySystem>();
        var inventory = entMan.System<InventorySystem>();

        var body = entMan.SpawnAttachedTo(BodyProto, coords);
        var mind = mindSys.CreateMind(null).Owner;
        mindSys.TransferTo(mind, body);

        foreach (var (slot, proto) in Gear)
        {
            Assert.That(inventory.TryEquip(body, entMan.SpawnAttachedTo(proto, coords), slot, true, true), Is.True,
                $"{BodyProto} couldn't wear {proto}.");
        }

        Assert.That(solutionSys.TryGetSolution(body, BloodstreamComponent.DefaultChemicalsSolutionName, out var chemicals),
            Is.True, $"{BodyProto} has no chemicals solution.");
        var fromBlood = new List<ReagentData> { new DnaData { DNA = "fleshbeast" } };
        solutionSys.TryAddReagent(chemicals!.Value, NaturalLetoferol, 30, data: fromBlood);
        solutionSys.TryAddReagent(chemicals.Value, Letoferol, 20);

        var stomachs = bodySys.GetBodyOrganEntityComps<StomachComponent>(body);
        Assert.That(stomachs, Is.Not.Empty, $"{BodyProto} has no stomach.");
        Assert.That(solutionSys.TryGetSolution(stomachs[0].Owner, StomachSystem.DefaultSolutionName, out var stomach),
            Is.True);
        solutionSys.TryAddReagent(stomach!.Value, Letoferol, 10);
        Assert.That(Letoferols(entMan, body), Is.EqualTo(FixedPoint2.New(60)));

        entMan.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
        var beast = entMan.System<PolymorphSystem>().PolymorphEntity(body, polymorph);
        Assert.That(beast, Is.Not.Null, $"{polymorph} didn't turn a dead body.");
        Assert.That(entMan.HasComponent<DropOriginalBodyOnDeathComponent>(beast!.Value), Is.True,
            $"{polymorph} turns bodies into a fleshbeast without {nameof(DropOriginalBodyOnDeathComponent)}.");
        AssertWearing(entMan, body, "The victim's gear dropped when it turned instead of staying on the body.");

        return (body, beast.Value, mind);
    }

    /// <summary>The organs inside a fleshbeast.</summary>
    private static List<EntityUid> Organs(IEntityManager entMan, EntityUid beast)
    {
        var organs = new List<EntityUid>();
        foreach (var organ in entMan.System<BodySystem>().GetBodyOrgans(beast))
        {
            organs.Add(organ.Id);
        }

        Assert.That(organs, Is.Not.Empty, "The fleshbeast has no organs to check.");
        return organs;
    }

    /// <summary>Checks no organ of the husk survived to be harvested or sold.</summary>
    private static void AssertDeleted(IEntityManager entMan, List<EntityUid> organs)
    {
        foreach (var organ in organs)
        {
            Assert.That(entMan.Deleted(organ), Is.True,
                $"{entMan.ToPrettyString(organ)} survived the husk's collapse and can be harvested.");
        }
    }

    /// <summary>
    /// Checks the body still wears the <see cref="Gear"/> it turned in.
    /// </summary>
    private static void AssertWearing(IEntityManager entMan, EntityUid body, string message)
    {
        var inventory = entMan.System<InventorySystem>();
        foreach (var (slot, proto) in Gear)
        {
            var worn = inventory.TryGetSlotEntity(body, slot, out var item)
                ? entMan.GetComponent<MetaDataComponent>(item.Value).EntityPrototype?.ID
                : null;
            Assert.That(worn, Is.EqualTo(proto), message);
        }
    }

    /// <summary>
    /// Checks the body is back on the map, dressed, holds the mind and carries no Letoferol.
    /// </summary>
    private static void AssertDropped(IEntityManager entMan, EntityUid map, EntityUid body, EntityUid mind)
    {
        Assert.That(entMan.Deleted(body), Is.False, "The original body was deleted.");
        AssertWearing(entMan, body, "The dropped body lost its gear.");
        Assert.That(entMan.GetComponent<TransformComponent>(body).MapUid, Is.EqualTo(map),
            "The original body didn't fall out onto the fleshbeast's map.");
        Assert.That(entMan.GetComponent<MetaDataComponent>(body).EntityPaused, Is.False);
        Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(body),
            "The mind didn't go back to the original body.");
        Assert.That(Letoferols(entMan, body), Is.EqualTo(FixedPoint2.Zero),
            "Letoferol left in the dropped body would turn it again.");
    }

    /// <summary>
    /// Both kinds of Letoferol across the body's own solutions and its organs'.
    /// </summary>
    private static FixedPoint2 Letoferols(IEntityManager entMan, EntityUid body)
    {
        var solutionSys = entMan.System<SharedSolutionContainerSystem>();
        var total = FixedPoint2.Zero;

        var holders = new List<EntityUid> { body };
        foreach (var organ in entMan.System<BodySystem>().GetBodyOrgans(body))
        {
            holders.Add(organ.Id);
        }

        foreach (var holder in holders)
        {
            foreach (var (_, soln) in solutionSys.EnumerateSolutions(holder))
            {
                total += soln.Comp.Solution.GetTotalPrototypeQuantity(Letoferol, NaturalLetoferol);
            }
        }

        return total;
    }
}
