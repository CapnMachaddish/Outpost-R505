#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.BloodChemistry;
using Content.Server._WG.BloodChemistry.EntityEffects;
using Content.Server.Body.Components;
using Content.Server.Chemistry.Components;
using Content.Server.EntityEffects.Effects;
using Content.Shared._WG.BloodChemistry;
using Content.Shared.Chemistry.Dispenser;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.BloodChemistry;

/// <summary>
/// The chemistry set is consistent: one fallback, nothing claimed twice, every round-start species' blood belongs to
/// its native chemistry, restoration chemicals and only they carry a gated blood restore, pickable bloods feed a
/// hemophage, and the dispenser stocks the three new elements within its slots.
/// </summary>
[TestFixture]
public sealed class BloodChemistryPrototypeTest
{
    /// <summary>Round-start species whose blood no chemistry names: machines run on hydraulic fluid.</summary>
    private static readonly HashSet<string> Unnamed = new() { "IPC", "Synth" };

    private static readonly ProtoId<ReagentDispenserInventoryPrototype> StandardInventory = "ChemDispenserStandardInventory";
    private static readonly EntProtoId ChemDispenser = "ChemDispenser";
    private static readonly string[] NewJugs = { "WGJugManganese", "WGJugCobalt", "WGJugVanadium" };

    [Test]
    public async Task NothingClaimedTwiceTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;

        await server.WaitAssertion(() =>
        {
            var reagents = new Dictionary<string, string>();
            var restorers = new Dictionary<string, string>();
            var natives = new Dictionary<string, string>();
            var fallbacks = new List<string>();

            void Claim(Dictionary<string, string> claims, string key, string chemistry, string what)
            {
                Assert.That(claims.TryAdd(key, chemistry), Is.True,
                    $"{chemistry}: {what} {key} is already claimed by {claims.GetValueOrDefault(key)}.");
            }

            Assert.Multiple(() =>
            {
                foreach (var chemistry in proto.EnumeratePrototypes<WGBloodChemistryPrototype>())
                {
                    if (chemistry.Fallback)
                        fallbacks.Add(chemistry.ID);

                    foreach (var reagent in chemistry.OtherReagents.Prepend(chemistry.Reagent))
                        Claim(reagents, reagent.Id, chemistry.ID, "blood reagent");

                    foreach (var reagent in chemistry.Restoration)
                        Claim(restorers, reagent.Id, chemistry.ID, "restoration chemical");

                    foreach (var species in chemistry.Species)
                        Claim(natives, species.Id, chemistry.ID, "native species");
                }

                Assert.That(fallbacks, Has.Count.EqualTo(1), $"Exactly one chemistry must be the fallback: {string.Join(", ", fallbacks)}.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SpeciesBloodIsNativeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var byReagent = new Dictionary<string, WGBloodChemistryPrototype>();
            foreach (var chemistry in proto.EnumeratePrototypes<WGBloodChemistryPrototype>())
            {
                foreach (var reagent in chemistry.OtherReagents.Prepend(chemistry.Reagent))
                    byReagent.TryAdd(reagent.Id, chemistry);
            }

            var skipped = new List<string>();
            var wrong = new List<string>();
            foreach (var species in proto.EnumeratePrototypes<SpeciesPrototype>().Where(s => s.RoundStart).OrderBy(s => s.ID))
            {
                if (!proto.Index(species.Prototype).TryComp<BloodstreamComponent>(out var bloodstream, factory))
                {
                    skipped.Add($"{species.ID} (no bloodstream)");
                    continue;
                }

                var blood = bloodstream.BloodReagent.Id;
                byReagent.TryGetValue(blood, out var actual);
                if (Unnamed.Contains(species.ID))
                {
                    skipped.Add($"{species.ID} ({blood})");
                    if (actual != null)
                        wrong.Add($"{species.ID} is skipped as unnamed, but its {blood} belongs to {actual.ID}");
                    continue;
                }

                var native = WGBloodChemistryRules.Native(proto, species.ID);
                if (actual == null)
                    wrong.Add($"{species.ID}: its blood {blood} belongs to no chemistry");
                else if (actual != native)
                    wrong.Add($"{species.ID}: its blood {blood} belongs to {actual.ID}, but its native chemistry is {native?.ID}");
            }

            Assert.That(wrong, Is.Empty,
                $"{string.Join("; ", wrong)}. Skipped: {(skipped.Count == 0 ? "none" : string.Join(", ", skipped))}.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RestorationEffectsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;

        await server.WaitAssertion(() =>
        {
            var restoration = proto.EnumeratePrototypes<WGBloodChemistryPrototype>()
                .SelectMany(c => c.Restoration)
                .Select(r => r.Id)
                .ToHashSet();
            var gated = proto.EnumeratePrototypes<ReagentPrototype>()
                .Where(RestoresBlood)
                .Select(r => r.ID)
                .ToHashSet();

            Assert.Multiple(() =>
            {
                Assert.That(restoration.Except(gated), Is.Empty,
                    "These restoration chemicals carry no ModifyBloodLevel gated by WGRestoresBlood.");
                Assert.That(gated.Except(restoration), Is.Empty,
                    "These reagents carry a gated blood restore but no chemistry names them.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Every pickable blood belongs to a meal of its own that a blood drinker can drink and that fills.</summary>
    [Test]
    public async Task PickableBloodsFeedHemophagesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;
        var meals = server.EntMan.System<WGBloodMealSystem>();

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var chemistry in proto.EnumeratePrototypes<WGBloodChemistryPrototype>().Where(c => c.Pickable))
                {
                    var reagent = chemistry.Reagent.Id;
                    var meal = meals.GetMeal(reagent);
                    Assert.That(meal.Reagents.Any(r => r.Id == reagent), Is.True,
                        $"{chemistry.ID} is pickable, but no meal lists its {reagent}.");
                    Assert.That(meal.Refused, Is.False, $"{chemistry.ID} is pickable, but {meal.ID} refuses its {reagent}.");
                    Assert.That(meal.Fill, Is.GreaterThan(0f), $"{chemistry.ID} is pickable, but {meal.ID} gives no blood.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DispenserStocksNewElementsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var inventory = proto.Index(StandardInventory).Inventory;
            Assert.That(proto.Index(ChemDispenser).TryComp<ReagentDispenserComponent>(out var found, factory), Is.True);
            var dispenser = found!;
            var slots = Math.Min(dispenser.NumSlots, dispenser.BaseNumStorageSlots);
            Assert.Multiple(() =>
            {
                Assert.That(dispenser.PackPrototypeId, Is.EqualTo(StandardInventory.Id));
                foreach (var jug in NewJugs)
                    Assert.That(inventory, Does.Contain(jug), $"The standard dispenser doesn't stock {jug}.");

                Assert.That(inventory, Has.Count.LessThanOrEqualTo(slots),
                    "The standard inventory has more jugs than a base dispenser has slots.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Whether a reagent has a ModifyBloodLevel gated by a passing-when-restoring WGRestoresBlood.</summary>
    private static bool RestoresBlood(ReagentPrototype reagent)
    {
        return reagent.Metabolisms != null
               && reagent.Metabolisms.Values.Any(entry => entry.Effects.Any(effect =>
                   effect is ModifyBloodLevel
                   && effect.Conditions != null
                   && effect.Conditions.Any(condition => condition is WGRestoresBlood { Restores: true })));
    }
}
