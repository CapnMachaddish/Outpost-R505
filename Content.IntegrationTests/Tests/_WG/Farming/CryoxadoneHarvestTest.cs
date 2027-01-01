using Content.Server.Botany;
using Content.Server.Botany.Components;
using Content.Server.Botany.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Farming;

/// <summary>A repeat-harvest plant made younger by cryoxadone still bears fruit after its usual wait.</summary>
[TestFixture]
public sealed class CryoxadoneHarvestTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: seed
  id: WGCryoxadoneHarvestTestSeed
  name: seeds-apple-name
  noun: seeds-noun-seeds
  displayName: seeds-apple-display-name
  plantRsi: Objects/Specific/Hydroponics/apple.rsi
  packetPrototype: AppleSeeds
  productPrototypes:
  - FoodApple
  harvestRepeat: Repeat
  lifespan: 55
  maturation: 6
  production: 6
  yield: 3
";

    [Test]
    public async Task RejuvenatedPlantFruitsAgain()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var plants = entMan.System<PlantHolderSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var tray = entMan.SpawnAttachedTo("hydroponicsTray", map.GridCoords);
            var holder = entMan.GetComponent<PlantHolderComponent>(tray);

            // An old plant that was picked just now. A dose leaves it at an age of 7 to 9, which is still mature.
            var seed = server.ProtoMan.Index<SeedPrototype>("WGCryoxadoneHarvestTestSeed");
            holder.Seed = seed;
            holder.Age = 40;
            holder.LastProduce = 40;
            holder.Harvest = false;
            holder.Dead = false;
            holder.SkipAging = 0;

            void Cycle()
            {
                // Only age matters here, so the plant is kept in perfect health.
                holder.Health = seed.Endurance;
                holder.WaterLevel = 100f;
                holder.NutritionLevel = 100f;
                holder.WeedLevel = 0f;
                holder.PestLevel = 0f;
                holder.Toxins = 0f;
                holder.MutationLevel = 0f;
                holder.ForceUpdate = true;
                plants.Update(tray, holder);
            }

            Assert.That(solutions.ResolveSolution(tray, holder.SoilSolutionName, ref holder.SoilSolution), Is.True);
            solutions.RemoveAllSolution(holder.SoilSolution!.Value);
            Assert.That(solutions.TryAddReagent(holder.SoilSolution!.Value, "Cryoxadone", 1), Is.True);
            Cycle();

            var young = holder.Age;
            Assert.That(young, Is.InRange(7, 9), "Cryoxadone didn't make the plant younger.");
            Assert.That(holder.Harvest, Is.False, "Cryoxadone gave fruit at once.");

            // One year more than the wait between harvests brings the fruit; the cycle limit only stops a plant that never ages.
            var due = young + (int) seed.Production + 1;
            for (var i = 0; i < 500 && !holder.Harvest && holder.Age < due; i++)
            {
                Cycle();
            }

            Assert.That(holder.Dead, Is.False);
            Assert.That(holder.Harvest, Is.True, $"No fruit at age {holder.Age}, {holder.Age - young} after the cryoxadone.");
            Assert.That(holder.Age, Is.EqualTo(due), "The fruit came before the usual wait.");
        });

        await pair.CleanReturnAsync();
    }
}
