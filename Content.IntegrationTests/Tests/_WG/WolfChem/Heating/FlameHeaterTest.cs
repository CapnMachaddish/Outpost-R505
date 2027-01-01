#nullable enable
using Content.Server._WG.WolfChem.Heating;
using Content.Shared._WG.WolfChem.Heating;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Item.ItemToggle;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.WolfChem.Heating;

/// <summary>A lit welder warms a beaker by 10 K a use and a lighter by 5 K; one that is out does nothing.</summary>
[TestFixture]
[TestOf(typeof(WGFlameHeaterSystem))]
public sealed class FlameHeaterTest
{
    [Test]
    [TestCase("Welder", 10f)]
    [TestCase("Lighter", 5f)]
    [TestCase("FlippoLighter", 5f)]
    public async Task LitFlameWarmsABeakerTest(string flame, float heat)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var heaters = entMan.System<WGFlameHeaterSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var tool = entMan.SpawnAttachedTo(flame, map.GridCoords);
            var beaker = entMan.SpawnAttachedTo("Beaker", map.GridCoords);
            var heater = new Entity<WGFlameHeaterComponent>(tool, entMan.GetComponent<WGFlameHeaterComponent>(tool));

            Assert.That(solutions.TryGetFitsInDispenser(beaker, out var found, out _), "The beaker holds no solution.");
            Entity<SolutionComponent> soln = found!.Value;
            Assert.That(solutions.TryAddReagent(soln, "Water", FixedPoint2.New(20)));
            var before = soln.Comp.Solution.Temperature;

            Assert.That(heaters.TryHeat(heater, beaker), Is.False, "An unlit flame heated the beaker.");
            Assert.That(entMan.System<ItemToggleSystem>().TryActivate(tool), "The flame would not light.");
            Assert.That(heaters.TryHeat(heater, beaker), "A lit flame did not heat the beaker.");
            Assert.That(soln.Comp.Solution.Temperature, Is.EqualTo(before + heat).Within(0.01f));

            var empty = entMan.SpawnAttachedTo("Beaker", map.GridCoords);
            Assert.That(heaters.TryHeat(heater, empty), Is.False, "An empty beaker was heated.");
        });

        await pair.CleanReturnAsync();
    }
}
