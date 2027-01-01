#nullable enable
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>Mixtures that ran into the reaction loop limit, which logs an error and so fails the test, settle.</summary>
[TestFixture]
[TestOf(typeof(ChemicalReactionSystem))]
public sealed class WGReactionLoopTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGReactionLoopTestContainer
  components:
  - type: SolutionContainerManager
    solutions:
      beaker:
        maxVol: 500

- type: reagent
  id: WGReactionLoopTestA
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing

- type: reagent
  id: WGReactionLoopTestB
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing

- type: reagent
  id: WGReactionLoopTestC
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing

- type: reaction
  id: WGReactionLoopTestReaction
  reactants:
    WGReactionLoopTestA:
      amount: 1
    WGReactionLoopTestB:
      amount: 0.9
  products:
    WGReactionLoopTestC: 1
";

    /// <summary>The last 0.01u of a reactant used at 0.9 a unit is used up, not reacted for nothing until the limit.</summary>
    [Test]
    public async Task TraceOfAReactantIsUsedUp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var solutions = server.System<SharedSolutionContainerSystem>();
            var beaker = server.EntMan.SpawnAttachedTo("WGReactionLoopTestContainer", map.GridCoords);
            Assert.That(solutions.TryGetSolution(beaker, "beaker", out var soln, out var solution));

            solutions.TryAddSolution(soln!.Value, new Solution("WGReactionLoopTestA", 50));
            solutions.TryAddSolution(soln.Value, new Solution("WGReactionLoopTestB", 5));

            Assert.Multiple(() =>
            {
                Assert.That(solution!.GetTotalPrototypeQuantity("WGReactionLoopTestB"), Is.EqualTo(FixedPoint2.Zero));
                Assert.That(solution.GetTotalPrototypeQuantity("WGReactionLoopTestC"), Is.LessThan(FixedPoint2.New(5.6)));
            });

            server.EntMan.DeleteEntity(beaker);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An electrolysis unit splits cold salt, and leaves salt hot enough to form again alone.</summary>
    [TestCase(293.15f, 0)]
    [TestCase(400f, 20)]
    public async Task ElectrolysisOfSaltSettles(float temperature, int saltLeft)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var solutions = server.System<SharedSolutionContainerSystem>();
            var beaker = server.EntMan.SpawnAttachedTo("WGReactionLoopTestContainer", map.GridCoords);
            var unit = server.EntMan.SpawnAttachedTo("MachineElectrolysisUnit", map.GridCoords);
            Assert.That(solutions.TryGetSolution(beaker, "beaker", out var soln, out var solution));

            solutions.TryAddSolution(soln!.Value, new Solution("TableSalt", 20));
            solutions.SetTemperature(soln.Value, temperature);
            server.System<ChemicalReactionSystem>().FullyReactSolution(soln.Value, server.EntMan.GetComponent<ReactionMixerComponent>(unit));

            Assert.That(solution!.GetTotalPrototypeQuantity("TableSalt"), Is.EqualTo(FixedPoint2.New(saltLeft)));
            Assert.That(solution.GetTotalPrototypeQuantity("Sodium"), Is.EqualTo(FixedPoint2.New((20 - saltLeft) / 2)));

            server.EntMan.DeleteEntity(beaker);
            server.EntMan.DeleteEntity(unit);
        });

        await pair.CleanReturnAsync();
    }
}
