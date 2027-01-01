#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Allergies;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Traits;
using Content.Shared._WG.Allergies;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Allergies;

/// <summary>
/// Two allergen traits add up on one character, a reaction reaches the stage its severity allows, epinephrine opens a
/// shut airway, and diphenhydramine ends the reaction. Theobromine Tolerance turns off theobromine's effects only.
/// </summary>
[TestFixture]
[TestOf(typeof(WGAllergySystem))]
public sealed class WGAllergyTest : WolfmedGameTest
{
    private static readonly ProtoId<TraitPrototype> Dairy = "WGAllergyDairy";
    private static readonly ProtoId<TraitPrototype> Bicaridine = "WGAllergyBicaridine";
    private static readonly ProtoId<TraitPrototype> Severe = "WGAllergySevere";
    private static readonly ProtoId<TraitPrototype> Tolerance = "WGTheobromineTolerance";

    [Test]
    public async Task ReactionStagesTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var traits = SEntMan.System<TraitSystem>();
            var allergies = SEntMan.System<WGAllergySystem>();

            var moderate = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            traits.WgApplyTraitEffects(moderate, SProtoMan.Index(Dairy));
            traits.WgApplyTraitEffects(moderate, SProtoMan.Index(Bicaridine));
            var moderateComp = SEntMan.GetComponent<WGAllergyComponent>(moderate);
            Assert.That(moderateComp.Allergens, Has.Count.EqualTo(6), "a second allergen trait replaced the first.");

            var severe = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            traits.WgApplyTraitEffects(severe, SProtoMan.Index(Severe));
            traits.WgApplyTraitEffects(severe, SProtoMan.Index(Bicaridine));
            var severeComp = SEntMan.GetComponent<WGAllergyComponent>(severe);

            allergies.Tick((severe, severeComp), 120f);
            Assert.That(severeComp.Stage, Is.EqualTo(WGAllergyStage.None), "a reaction with nothing in the blood.");

            Inject(moderate, "Bicaridine", 5);
            Inject(severe, "Bicaridine", 5);
            allergies.Tick((moderate, moderateComp), 60f);
            allergies.Tick((severe, severeComp), 60f);
            Assert.Multiple(() =>
            {
                Assert.That(moderateComp.Stage, Is.EqualTo(WGAllergyStage.Sick), "a moderate allergy stops short of the airway.");
                Assert.That(severeComp.Stage, Is.EqualTo(WGAllergyStage.Airway));
                Assert.That(allergies.AirwayShut(severeComp), Is.True);
            });

            var breath = new InhaleLocationEvent();
            SEntMan.EventBus.RaiseLocalEvent(severe, ref breath);
            Assert.That(breath.Gas?.TotalMoles, Is.EqualTo(0f), "a shut airway drew breath.");

            Inject(severe, "Epinephrine", 5);
            allergies.Tick((severe, severeComp), 1f);
            Assert.That(allergies.AirwayShut(severeComp), Is.False, "epinephrine did not open the airway.");

            Inject(severe, "Diphenhydramine", 5);
            allergies.Tick((severe, severeComp), 15f);
            Assert.That(severeComp.Stage, Is.EqualTo(WGAllergyStage.None), "an antihistamine did not end the reaction.");
        });
    }

    /// <summary>#2954: a severe allergy shuts the airway 20 seconds in, or 10 from 20 u, and it stays shut three minutes.</summary>
    [Test]
    public async Task SevereAllergyShutsFastAndLastsTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var traits = SEntMan.System<TraitSystem>();
            var allergies = SEntMan.System<WGAllergySystem>();

            Entity<WGAllergyComponent> Allergic()
            {
                var body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                traits.WgApplyTraitEffects(body, SProtoMan.Index(Severe));
                traits.WgApplyTraitEffects(body, SProtoMan.Index(Bicaridine));
                return (body, SEntMan.GetComponent<WGAllergyComponent>(body));
            }

            // Seconds of the system's own two-second ticks until the airway shuts.
            float Shuts(Entity<WGAllergyComponent> ent)
            {
                for (var seconds = 2f; seconds <= 60f; seconds += 2f)
                {
                    allergies.Tick(ent, 2f);
                    if (ent.Comp.Stage == WGAllergyStage.Airway)
                        return seconds;
                }

                return 0f;
            }

            var sip = Allergic();
            Inject(sip, "Bicaridine", 5);
            Assert.That(Shuts(sip), Is.EqualTo(20f), "a severe reaction's own pace.");

            // Half of it still in the stomach: the dose is the two together.
            var gulp = Allergic();
            Inject(gulp, "Bicaridine", 10);
            Swallow(gulp, "Bicaridine", 10);
            Assert.That(Shuts(gulp), Is.EqualTo(10f), "20 u didn't act twice as fast.");

            // The allergen goes; the airway stays shut for the rest of the three minutes, then opens.
            Metabolise(sip, "Bicaridine", 100);
            for (var seconds = 2; seconds <= 178; seconds += 2)
            {
                allergies.Tick(sip, 2f);
            }

            Assert.That(allergies.AirwayShut(sip.Comp), Is.True, "it opened before three minutes.");
            allergies.Tick(sip, 2f);
            Assert.That(allergies.AirwayShut(sip.Comp), Is.False, "it stayed shut past three minutes.");

            Inject(gulp, "Diphenhydramine", 5);
            allergies.Tick(gulp, 15f);
            Assert.That(gulp.Comp.Stage, Is.EqualTo(WGAllergyStage.None), "an antihistamine did not end the attack.");

            // Two shots of 10 u, each partly metabolised before the first tick, are still 20 u.
            var split = Allergic();
            Inject(split, "Bicaridine", 10);
            Metabolise(split, "Bicaridine", 2);
            Inject(split, "Bicaridine", 10);
            Metabolise(split, "Bicaridine", 2);
            Assert.That(Shuts(split), Is.EqualTo(10f), "metabolism undercut the dose.");

            // A big dose that has run its course leaves nothing behind for the next, small one.
            var again = Allergic();
            Inject(again, "Bicaridine", 20);
            allergies.Tick(again, 2f);
            Metabolise(again, "Bicaridine", 100);
            allergies.Tick(again, 60f);
            Assert.That(again.Comp.Stage, Is.EqualTo(WGAllergyStage.None), "the first reaction did not end.");
            Inject(again, "Bicaridine", 5);
            Assert.That(Shuts(again), Is.EqualTo(20f), "the old dose carried over.");
        });
    }

    [Test]
    public async Task TheobromineToleranceTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var condition = new WGNotTolerated { Reagent = "Theobromine" };
            var other = new WGNotTolerated { Reagent = "Allicin" };
            var body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var args = new EntityEffectBaseArgs(body, SEntMan);
            Assert.That(condition.Condition(args), Is.True);

            SEntMan.AddComponents(body, SProtoMan.Index(Tolerance).Components, false);
            Assert.Multiple(() =>
            {
                Assert.That(condition.Condition(args), Is.False, "the trait left theobromine poisonous.");
                Assert.That(other.Condition(args), Is.True, "the trait covers theobromine only.");
            });
        });
    }

    private void Inject(EntityUid body, string reagent, int units)
    {
        var name = SEntMan.GetComponent<BloodstreamComponent>(body).ChemicalSolutionName;
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        Assert.That(solutions.TryGetSolution(body, name, out var chemicals, out _), Is.True);
        Assert.That(solutions.TryAddSolution(chemicals!.Value, new Solution(reagent, FixedPoint2.New(units))), Is.True);
    }

    /// <summary>Takes up to that much of a reagent out of the blood, as metabolism does.</summary>
    private void Metabolise(EntityUid body, string reagent, int units)
    {
        var name = SEntMan.GetComponent<BloodstreamComponent>(body).ChemicalSolutionName;
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        Assert.That(solutions.TryGetSolution(body, name, out var chemicals, out _), Is.True);
        solutions.RemoveReagent(chemicals!.Value, reagent, FixedPoint2.New(units));
    }

    private void Swallow(EntityUid body, string reagent, int units)
    {
        var stomach = SEntMan.System<SharedBodySystem>().GetBodyOrganEntityComps<StomachComponent>(body).First();
        var swallowed = new Solution(reagent, FixedPoint2.New(units));
        Assert.That(SEntMan.System<StomachSystem>().TryTransferSolution(stomach.Owner, swallowed), Is.True);
    }
}
