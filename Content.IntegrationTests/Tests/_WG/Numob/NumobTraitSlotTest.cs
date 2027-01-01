#nullable enable
using System.Linq;
using System.Collections.Generic;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Server._WG.Numob;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server._WG.Numob.HTN.Preconditions;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>A trait's <c>slots</c> put its subtrees into the shared layers' slot compounds, once each.</summary>
[TestFixture]
[TestOf(typeof(MobTraitSlotSystem))]
public sealed class NumobTraitSlotTest
{
    private const string Slot = "WGNumobSlotIdle";
    private const string Subtree = "WGTestNumobSlotSubtree";

    // The subtree never runs (chance 0), so filling the real slot changes no mob in other tests.
    [TestPrototypes]
    private const string Prototypes = @"
- type: mobFamily
  id: WGTestNumobSlotFamily
  desc: A civilian with one additional slot trait.
  priority: -1100
  traits: [ WGCivilianBody, WGTestNumobSlotTrait ]

- type: htnCompound
  id: WGTestNumobSlotSubtree
  branches:
  - preconditions:
    - !type:MobChancePrecondition
      chance: 0
    tasks:
    - !type:HTNPrimitiveTask
      operator: !type:MobWaitOperator
        min: 1
        max: 1

- type: mobTrait
  id: WGTestNumobSlotTrait
  layer: Ability
  slots:
    WGNumobSlotIdle: [ WGTestNumobSlotSubtree ]

- type: mobTrait
  id: WGTestNumobSlotTraitTwin
  layer: Ability
  slots:
    WGNumobSlotIdle: [ WGTestNumobSlotSubtree ]
";

    [Test]
    public async Task TraitFillsSlotOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var map = await pair.CreateTestMap();
        var slots = server.System<MobTraitSlotSystem>();

        await server.WaitAssertion(() =>
        {
            Assert.That(Count(proto), Is.EqualTo(1), "Two traits naming the same subtree fill the slot once.");

            // Filling again, as a prototype reload does, takes the old branches out first.
            slots.Fill();
            Assert.That(Count(proto), Is.EqualTo(1));
            var branch = proto.Index<HTNCompoundPrototype>(Slot).Branches.Single(b =>
                b.Tasks.SingleOrDefault() is HTNCompoundTask { Task: Subtree });
            var gate = branch.Preconditions.OfType<MobTraitPrecondition>().Single();
            var board = new NPCBlackboard();
            var system = server.System<NumobSystem>();
            foreach (var trait in new[] { "WGTestNumobSlotTrait", "WGTestNumobSlotTraitTwin" })
            {
                var mob = server.EntMan.SpawnAttachedTo("WGMobCivilian", map.GridCoords);
                board.SetValue(NPCBlackboard.Owner, mob);
                var ai = server.EntMan.GetComponent<NumobComponent>(mob);
                Assert.That(gate.IsMet(board), Is.False);
                ai.Traits.Add(trait);
                system.ReapplyTraits(mob);
                Assert.That(gate.IsMet(board), Is.True);
                var htn = server.EntMan.GetComponent<HTNComponent>(mob);
                var wait = (HTNPrimitiveTask) proto.Index<HTNCompoundPrototype>(Subtree).Branches[0].Tasks[0];
                htn.Plan = new HTNPlan(new List<HTNPrimitiveTask> { wait }, new List<int>(),
                    new List<Dictionary<string, object>?> { null });
                wait.Operator.Startup(htn.Blackboard);
                ai.Traits.Remove(trait);
                system.ReapplyTraits(mob);
                Assert.That(gate.IsMet(board), Is.False);

                Assert.That(htn.Plan, Is.Null, "Removed behavior was still running.");
                Assert.That(htn.Blackboard.ContainsKey("MobWaitUntil"), Is.False);
                ai.Family = "WGTestNumobSlotFamily";
                system.ReapplyTraits(mob);
                Assert.That(gate.IsMet(board), Is.True);
                ai.Family = "WGCivilians";
                system.ReapplyTraits(mob);
                Assert.That(gate.IsMet(board), Is.False);
            }
        });

        await pair.CleanReturnAsync();
    }

    private static int Count(IPrototypeManager proto)
    {
        return proto.Index<HTNCompoundPrototype>(Slot).Branches.Count(branch =>
            branch.Tasks.Count == 1 && branch.Tasks[0] is HTNCompoundTask { Task: Subtree });
    }
}
