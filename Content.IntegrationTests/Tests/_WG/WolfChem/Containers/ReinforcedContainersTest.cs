using System.Linq;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.Interaction;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Research.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.WolfChem.Containers;

/// <summary>
/// Reinforced vials and bottles hold 60u, take an injector pen, survive what breaks a glass one, and are printed like the
/// reinforced jug.
/// </summary>
[TestFixture]
public sealed class ReinforcedContainersTest
{
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly ProtoId<TechnologyPrototype> Technology = "AdvancedCleaning";
    private static readonly ProtoId<LatheRecipePackPrototype> Pack = "NFMedical";

    [TestCase("WGReinforcedVial", "BaseChemistryEmptyVial", "beaker")]
    [TestCase("WGReinforcedBottle", "ChemistryEmptyBottle01", "drink")]
    public async Task HoldsTwiceAndSurvives(string reinforcedId, string glassId, string solutionName)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid reinforced = default, glass = default;

        await server.WaitAssertion(() =>
        {
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            reinforced = entMan.SpawnAttachedTo(reinforcedId, map.GridCoords);
            glass = entMan.SpawnAttachedTo(glassId, map.GridCoords);

            Assert.That(solutions.TryGetSolution(reinforced, solutionName, out var filled, out var strong), Is.True);
            Assert.That(solutions.TryGetSolution(glass, solutionName, out _, out var weak), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(strong!.MaxVolume, Is.EqualTo(FixedPoint2.New(60)));
                Assert.That(strong.MaxVolume, Is.EqualTo(weak!.MaxVolume * 2), "not twice the glass one.");
                Assert.That(entMan.HasComponent<SpillableComponent>(reinforced), Is.False, "it can be spilled.");
                Assert.That(solutions.TryGetInjectableSolution(reinforced, out _, out _), Is.True,
                    "an injector pen can't fill it.");
                if (solutionName == "drink")
                {
                    Assert.That(solutions.TryGetInjectableSolution(glass, out _, out _), Is.True,
                        "an injector pen can't fill the glass bottle.");
                }
            });
            Assert.That(solutions.TryAddReagent(filled!.Value, "Water", FixedPoint2.New(60), out _), Is.True);

            var blast = new DamageSpecifier(server.ProtoMan.Index(Blunt), FixedPoint2.New(500));
            var damageable = entMan.System<DamageableSystem>();
            damageable.TryChangeDamage(reinforced, blast, true);
            damageable.TryChangeDamage(glass, blast, true);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(glass), Is.False, "the glass one survived, so this proves nothing.");
            Assert.That(entMan.EntityExists(reinforced), Is.True, "the reinforced one broke.");
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(reinforced, solutionName, out _, out var kept), Is.True);
            Assert.That(kept!.Volume, Is.EqualTo(FixedPoint2.New(60)), "the reinforced one lost its contents.");

            Assert.Multiple(() =>
            {
                Assert.That(server.ProtoMan.Index(Technology).RecipeUnlocks.Select(id => id.Id), Does.Contain(reinforcedId));
                Assert.That(server.ProtoMan.Index(Pack).Recipes.Select(id => id.Id), Does.Contain(reinforcedId));
            });
            entMan.DeleteEntity(reinforced);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#3175: a filled medipen used on a bottle empties into it, reinforced or glass.</summary>
    [Test]
    public async Task MedipenEmptiesIntoBothBottles()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var medic = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            foreach (var id in new[] { "WGReinforcedBottle", "ChemistryEmptyBottle01" })
            {
                var bottle = entMan.SpawnAttachedTo(id, map.GridCoords);
                var pen = entMan.SpawnAttachedTo("EmergencyMedipen", map.GridCoords);
                entMan.EventBus.RaiseLocalEvent(pen, new AfterInteractEvent(medic, pen, bottle, map.GridCoords, true));

                Assert.That(solutions.TryGetSolution(bottle, "drink", out _, out var held), Is.True, id);
                Assert.That(held!.GetTotalPrototypeQuantity("Epinephrine"), Is.EqualTo(FixedPoint2.New(12)), id);
            }
        });

        await pair.CleanReturnAsync();
    }
}
