#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>
/// Choosing only among reactions whose reactants are all there leaves the same solution as upstream's way, which put every
/// reaction of each reagent in one sorted set. The reactions compete for reagents, so another order gives other amounts.
/// </summary>
[TestFixture]
[TestOf(typeof(ChemicalReactionSystem))]
public sealed class WGReactionChoiceTest
{
    private const string Prefix = "WGReactionChoice";

    /// <summary>What ChemicalReactionSystem allows a solution before it gives up with an error.</summary>
    private const int MaxSteps = 20;

    // Mix makes C, the first reactant of Chain and the second of Late; Rival outranks Mix for A; Late is only found by
    // its product C, as it is filed under E. Lump takes whole units only, and Late needs a catalyst.
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGReactionChoiceBeaker
  components:
  - type: SolutionContainerManager
    solutions:
      beaker:
        maxVol: 1000
        canMix: true

- type: reagent
  id: WGReactionChoiceA
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing

- type: reagent
  id: WGReactionChoiceB
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing

- type: reagent
  id: WGReactionChoiceC
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing

- type: reagent
  id: WGReactionChoiceD
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing

- type: reagent
  id: WGReactionChoiceE
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing

- type: reagent
  id: WGReactionChoiceF
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing

- type: reagent
  id: WGReactionChoiceG
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing

- type: reaction
  id: WGReactionChoiceMix
  reactants:
    WGReactionChoiceA:
      amount: 1
    WGReactionChoiceB:
      amount: 1
  products:
    WGReactionChoiceC: 1

- type: reaction
  id: WGReactionChoiceRival
  priority: 1
  reactants:
    WGReactionChoiceA:
      amount: 1
    WGReactionChoiceD:
      amount: 2
  products:
    WGReactionChoiceF: 1

- type: reaction
  id: WGReactionChoiceChain
  reactants:
    WGReactionChoiceC:
      amount: 1
    WGReactionChoiceD:
      amount: 1
  products:
    WGReactionChoiceF: 2

- type: reaction
  id: WGReactionChoiceLate
  reactants:
    WGReactionChoiceE:
      amount: 1
      catalyst: true
    WGReactionChoiceC:
      amount: 1
  products:
    WGReactionChoiceG: 1

- type: reaction
  id: WGReactionChoiceLump
  quantized: true
  reactants:
    WGReactionChoiceF:
      amount: 3
    WGReactionChoiceB:
      amount: 1
  products:
    WGReactionChoiceG: 2
";

    [Test]
    public async Task SameResultAsTheWholeSet()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var solutions = server.System<SharedSolutionContainerSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var reactions = protoMan.EnumeratePrototypes<ReactionPrototype>().Where(r => r.ID.StartsWith(Prefix)).ToList();
            Assert.That(reactions, Has.Count.EqualTo(5));

            var random = new System.Random(1455);
            var chained = 0;
            for (var run = 0; run < 80; run++)
            {
                var mix = new Solution();
                foreach (var letter in "ABCDE".OrderBy(_ => random.Next()))
                {
                    // Two entries of one reagent that differ only in their data, as the blood of two people does.
                    for (var entry = 0; entry < 2; entry++)
                    {
                        var data = new List<ReagentData> { new DnaData { DNA = entry.ToString() } };
                        if (random.Next(3) != 0)
                            mix.AddReagent(new ReagentId(Prefix + letter, data), FixedPoint2.New(random.Next(1, 9) * 2));
                    }
                }

                var start = string.Join(", ", mix.Contents.Select(r => $"{r.Reagent.Prototype} {r.Quantity}"));
                var expected = new Solution(mix);
                var steps = ReactAsBefore(expected, reactions);
                if (steps >= MaxSteps)
                    continue;

                if (steps > 1)
                    chained++;

                var beaker = entMan.SpawnAttachedTo("WGReactionChoiceBeaker", map.GridCoords);
                Assert.That(solutions.TryGetSolution(beaker, "beaker", out Entity<SolutionComponent>? held, out Solution? solution), Is.True);
                Assert.That(solutions.TryAddSolution(held!.Value, mix), Is.True);
                Assert.That(Amounts(solution!), Is.EqualTo(Amounts(expected)), $"Another result from {start}.");
                entMan.DeleteEntity(beaker);
            }

            Assert.That(chained, Is.GreaterThan(20), "Too few mixes reacted more than once to tell the order.");
        });

        await pair.CleanReturnAsync();
        return;

        static string Amounts(Solution solution) =>
            string.Join(", ", solution.Contents
                .GroupBy(r => r.Reagent.Prototype)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => $"{g.Key} {g.Aggregate(FixedPoint2.Zero, (sum, r) => sum + r.Quantity)}"));
    }

    /// <summary>Upstream's selection and its arithmetic; the reactions here have no temperature, mixer or effect to mind.</summary>
    private static int ReactAsBefore(Solution solution, List<ReactionPrototype> all)
    {
        var set = new SortedSet<ReactionPrototype>();
        foreach (var held in solution.Contents)
        {
            set.UnionWith(all.Where(r => r.Reactants.Keys.First() == held.Reagent.Prototype));
        }

        for (var step = 0; step < MaxSteps; step++)
        {
            ReactionPrototype? next = null;
            var units = FixedPoint2.Zero;
            foreach (var reaction in set)
            {
                units = Units(solution, reaction);
                if (units <= FixedPoint2.Zero)
                    continue;

                next = reaction;
                break;
            }

            if (next == null)
                return step;

            foreach (var (id, reactant) in next.Reactants)
            {
                if (reactant.Catalyst)
                    continue;

                var amount = units * reactant.Amount;
                solution.RemoveReagent(id, amount == FixedPoint2.Zero ? FixedPoint2.Epsilon : amount, ignoreReagentData: true);
            }

            foreach (var (id, amount) in next.Products)
            {
                solution.AddReagent(id, amount * units);
                set.UnionWith(all.Where(r => r.Reactants.ContainsKey(id)));
            }
        }

        return MaxSteps;
    }

    private static FixedPoint2 Units(Solution solution, ReactionPrototype reaction)
    {
        var units = FixedPoint2.MaxValue;
        foreach (var (id, reactant) in reaction.Reactants)
        {
            var held = solution.GetTotalPrototypeQuantity(id);
            if (held <= FixedPoint2.Zero)
                return FixedPoint2.Zero;

            if (!reactant.Catalyst)
                units = FixedPoint2.Min(units, held / reactant.Amount);
        }

        return reaction.Quantized ? FixedPoint2.New((int) units) : units;
    }
}
