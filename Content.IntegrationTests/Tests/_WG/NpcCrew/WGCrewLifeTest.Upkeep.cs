#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Server.NPC.HTN.PrimitiveTasks.Operators;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Tag;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

/// <summary>
/// Crew upkeep: a revived deckhand keeps his repair tool and climbs out of the bed he was left in, a stripped
/// crewman puts his own clothes back on, a janitor bins a spent medipen and leaves another janitor's alone, and a
/// crewman with nothing on sits down for his break.
/// </summary>
public sealed partial class WGCrewLifeTest
{
    [Test]
    public async Task RevivedCrewGetBackToWork()
    {
        var scene = await Setup();
        var entMan = scene.Pair.Server.EntMan;
        EntityUid deckhand = default;
        await scene.Pair.Server.WaitAssertion(() =>
        {
            var mobs = entMan.System<MobStateSystem>();
            deckhand = Crewman(entMan, scene, "WGCrewDeckhand");
            var srd = WGCrewTest.CarriedSrd(entMan, deckhand);

            mobs.ChangeMobState(deckhand, MobState.Dead);
            Assert.That(entMan.HasComponent<ShipRepairToolComponent>(deckhand), Is.False, "The repair tool is a separate item.");
            mobs.ChangeMobState(deckhand, MobState.Alive);
            Assert.That(WGCrewTest.CarriedSrd(entMan, deckhand), Is.EqualTo(srd), "Revival must not duplicate the tool.");

            // Getting up is tried on a crewman who never died: a forced revival leaves Wolfmed's consciousness to
            // catch up, which is the medic's business, not this test's.
            deckhand = Crewman(entMan, scene, "WGCrewDeckhand", -1, -1);
            var bedAt = scene.Origin.Offset(new System.Numerics.Vector2(1, 1));
            var bed = entMan.SpawnAttachedTo("MedicalBed", bedAt);
            entMan.System<SharedTransformSystem>().SetCoordinates(deckhand, bedAt);
            Assert.That(entMan.System<SharedBuckleSystem>().TryBuckle(deckhand, deckhand, bed, popup: false), Is.True,
                "Precondition: the medic left him in a bed.");
            Assert.That(entMan.System<WGCrewMedicSystem>().IsDown(deckhand), Is.False, "Precondition: he is up.");
        });

        // Past the buckle's unbuckle delay.
        await scene.Pair.RunTicksSync(60);
        await scene.Pair.Server.WaitAssertion(() =>
        {
            entMan.System<WGCrewRoutineSystem>().GetUp(deckhand);
            Assert.That(entMan.GetComponent<BuckleComponent>(deckhand).BuckledTo, Is.Null, "Well and nobody seeing to him, he gets up.");
        });

        await scene.Pair.CleanReturnAsync();
    }

    [Test]
    public async Task StrippedCrewDressAgain()
    {
        var scene = await Setup();
        var entMan = scene.Pair.Server.EntMan;
        await scene.Pair.Server.WaitAssertion(() =>
        {
            var inventory = entMan.System<InventorySystem>();
            var outfits = entMan.System<WGCrewOutfitSystem>();
            var janitor = Crewman(entMan, scene, "WGCrewJanitor");
            outfits.Remember(janitor);
            Assert.That(inventory.TryGetSlotEntity(janitor, "shoes", out var shoes), Is.True, "Precondition: he wears shoes.");
            Assert.That(inventory.TryUnequip(janitor, "shoes", silent: true, force: true), Is.True, "Precondition: they come off.");
            Assert.That(inventory.TryGetSlotEntity(janitor, "shoes", out _), Is.False);

            Assert.That(outfits.TryFindPiece(janitor, out var piece, out var slot, out _), Is.True, "He goes for his own shoes.");
            Assert.That(piece, Is.EqualTo(shoes));
            Assert.That(slot, Is.EqualTo("shoes"));
            Assert.That(entMan.System<WGCrewSleepSystem>().StaysAwake(janitor), Is.True);
            Assert.That(inventory.TryEquip(janitor, piece, slot, silent: true, force: true));
            Assert.That(outfits.Wear(janitor, piece, slot), Is.False, "A stale walk cannot take an equipped item.");
            Assert.That(inventory.TryUnequip(janitor, slot, silent: true, force: true));
            Assert.That(outfits.Wear(janitor, piece, slot), Is.True, "He takes them from where they lie.");
            Assert.That(inventory.TryGetSlotEntity(janitor, "shoes", out var worn) && worn == shoes, Is.True, "And puts them back on.");
        });

        await scene.Pair.CleanReturnAsync();
    }

    /// <summary>A crewman given another jumpsuit from the wardrobe keeps his ID and what is in his pockets.</summary>
    [Test]
    public async Task NewJumpsuitKeepsIdAndPockets()
    {
        var scene = await Setup();
        var entMan = scene.Pair.Server.EntMan;
        await scene.Pair.Server.WaitAssertion(() =>
        {
            var inventory = entMan.System<InventorySystem>();
            var deckhand = Crewman(entMan, scene, "WGCrewDeckhand");
            var crew = entMan.GetComponent<WGCrewComponent>(deckhand);
            // Crew get a card only on a grid that counts as a ship.
            if (!inventory.TryGetSlotEntity(deckhand, "id", out _))
            {
                var card = entMan.SpawnAttachedTo("PassengerIDCard", scene.Origin);
                Assert.That(inventory.TryEquip(deckhand, card, "id", silent: true, force: true), Is.True, "Precondition: he takes a card.");
            }

            var carried = new Dictionary<string, EntityUid>();
            foreach (var slot in new[] { "id", "pocket1", "pocket2" })
            {
                if (inventory.TryGetSlotEntity(deckhand, slot, out var item))
                    carried[slot] = item.Value;
            }

            Assert.That(carried, Contains.Key("id"), "Precondition: he has an ID.");
            Assert.That(carried, Has.Count.GreaterThan(1), "Precondition: he has something in a pocket.");
            Assert.That(inventory.TryGetSlotEntity(deckhand, "jumpsuit", out var first), Is.True, "Precondition: he wears a jumpsuit.");

            // The wardrobe changes a jumpsuit by chance.
            var now = first;
            for (var i = 0; i < 100 && now == first; i++)
            {
                entMan.System<WGCrewOutfitSystem>().Dress(deckhand, crew);
                Assert.That(inventory.TryGetSlotEntity(deckhand, "jumpsuit", out now), Is.True, "He was left without a jumpsuit.");
            }

            Assert.That(now, Is.Not.EqualTo(first), "Precondition: the wardrobe gave him another jumpsuit.");
            Assert.Multiple(() =>
            {
                foreach (var (slot, item) in carried)
                    Assert.That(inventory.TryGetSlotEntity(deckhand, slot, out var held) && held == item, Is.True, $"He dropped what was in {slot}.");
            });
        });

        await scene.Pair.CleanReturnAsync();
    }

    [Test]
    public async Task JanitorsBinSpentPens()
    {
        var scene = await Setup();
        var entMan = scene.Pair.Server.EntMan;
        await scene.Pair.Server.WaitAssertion(() =>
        {
            var janitor = Crewman(entMan, scene, "WGCrewJanitor");
            var bin = entMan.SpawnAttachedTo("DisposalUnit", scene.Origin.Offset(new System.Numerics.Vector2(0, 1)));
            if (!entMan.GetComponent<TransformComponent>(bin).Anchored)
                entMan.System<SharedTransformSystem>().AnchorEntity(bin);
            var pen = entMan.SpawnAttachedTo("BruteAutoInjector", scene.Origin.Offset(new System.Numerics.Vector2(1, 0)));
            entMan.System<TagSystem>().AddTag(pen, "Trash");

            Assert.That(WGCrewTree.RunBranch<MobTakeItemOperator>(entMan, janitor, "WGCrewJanitorCompound"), Is.EqualTo(HTNOperatorStatus.Finished),
                "The janitor goes for the spent pen.");
            Assert.That(entMan.System<SharedHandsSystem>().IsHolding(janitor, pen, out _), Is.True, "He picks it up.");
            Assert.That(WGCrewTree.RunBranch<MobUseOnOperator>(entMan, janitor, "WGCrewJanitorCompound"), Is.EqualTo(HTNOperatorStatus.Finished),
                "With it in hand he goes for the bin.");
            Assert.That(entMan.System<SharedHandsSystem>().IsHolding(janitor, pen, out _), Is.False, "He lets go of it at the bin.");
            Assert.That(entMan.System<SharedContainerSystem>().TryGetContainingContainer(pen, out var container) && container.Owner == bin,
                Is.True, "It is in the bin.");
        });

        await scene.Pair.CleanReturnAsync();
    }

    [Test]
    public async Task JanitorsLeaveEachOthersRubbish()
    {
        var scene = await Setup();
        var entMan = scene.Pair.Server.EntMan;
        await scene.Pair.Server.WaitAssertion(() =>
        {
            var first = Crewman(entMan, scene, "WGCrewJanitor");
            var second = Crewman(entMan, scene, "WGCrewJanitor", 0, -1);
            var bin = entMan.SpawnAttachedTo("DisposalUnit", scene.Origin.Offset(new System.Numerics.Vector2(0, 1)));
            if (!entMan.GetComponent<TransformComponent>(bin).Anchored)
                entMan.System<SharedTransformSystem>().AnchorEntity(bin);
            var pen = entMan.SpawnAttachedTo("BruteAutoInjector", scene.Origin.Offset(new System.Numerics.Vector2(1, 0)));
            entMan.System<TagSystem>().AddTag(pen, "Trash");

            var errands = entMan.System<MobErrandSystem>();
            Assert.That(errands.TryClaim(first, pen, System.TimeSpan.FromMinutes(1)), Is.True);
            Assert.That(WGCrewTree.RunBranch<MobTakeItemOperator>(entMan, second, "WGCrewJanitorCompound"), Is.Null,
                "The pen another janitor is after is left to him.");
            errands.Release(first, pen);
            errands.Reject(pen, System.TimeSpan.FromMinutes(1));
            Assert.That(errands.Free(first, pen), Is.False, "A piece nobody could get is left alone a while.");
        });

        await scene.Pair.CleanReturnAsync();
    }

    [Test]
    public async Task CrewSitDownOnABreak()
    {
        var scene = await Setup();
        var entMan = scene.Pair.Server.EntMan;
        await scene.Pair.Server.WaitAssertion(() =>
        {
            var downtime = entMan.System<WGCrewDowntimeSystem>();
            var board = entMan.System<MobWorkBoardSystem>();
            var deckhand = Crewman(entMan, scene, "WGCrewDeckhand");
            var chair = entMan.SpawnAttachedTo("Chair", scene.Origin.Offset(new System.Numerics.Vector2(1, 0)));
            if (!entMan.GetComponent<TransformComponent>(chair).Anchored)
                entMan.System<SharedTransformSystem>().AnchorEntity(chair);
            var worker = entMan.EnsureComponent<MobWorkerComponent>(deckhand);

            // Breaks come from the work board, the same scheduler civilians use; the crew module only vetoes them.
            Assert.That(board.TryStartBreak((deckhand, worker)), Is.True, "With nothing on, his break may start.");
            Assert.That(downtime.OnBreak(deckhand), Is.True, "He is on his break.");
            Assert.That(board.TryStartBreak((deckhand, worker)), Is.False, "One break at a time.");

            // No machine aboard, so the snack and the drink are out: he sits down in the free chair a while.
            Assert.That(WGCrewTree.RunBranch<MobSitOperator>(entMan, deckhand, "WGNumobSitCompound"), Is.EqualTo(HTNOperatorStatus.Continuing));
            Assert.That(entMan.GetComponent<BuckleComponent>(deckhand).BuckledTo, Is.EqualTo(chair), "In the free chair.");

            downtime.EndBreak(deckhand);
            Assert.That(downtime.OnBreak(deckhand), Is.False, "Called off, the break is over.");
        });

        await scene.Pair.CleanReturnAsync();
    }
}
