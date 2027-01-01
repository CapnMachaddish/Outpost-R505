#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server._WG.Allergies;
using Content.Server._WG.Wolfmed.Autodoc;
using Content.Server._WG.Wolfmed.Wounds;
using Content.Server.Body.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Allergies;
using Content.Shared._WG.Wolfmed.Autodoc;
using Content.Shared._WG.Wolfmed.EntityEffects;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>Phytoncin, the antibiotic for a patient allergic to spaceacillin: weaker, made from plants, and taken by the pod.</summary>
[TestFixture]
public sealed class SecondAntibioticTest : WolfmedGameTest
{
    private const string First = "Spaceacillin";
    private const string Second = "WGPhytoncin";
    private static readonly ProtoId<DamageTypePrototype> Slash = "Slash";

    public override PoolSettings PoolSettings => PsDisconnected;

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestSecondAntibioticPod
  parent: WGMachineAutodoc
  components:
  - type: ApcPowerReceiver
    needsPower: false

- type: entity
  id: WGTestAntibioticBeaker
  parent: Beaker
  components:
  - type: SolutionContainerManager
    solutions:
      beaker:
        maxVol: 50
";

    private WolfmedInfectionSystem Infection => SEntMan.System<WolfmedInfectionSystem>();
    private SharedSolutionContainerSystem Solutions => SEntMan.System<SharedSolutionContainerSystem>();

    /// <summary>It mixes from what comes out of garlic, and a unit does less than one of spaceacillin.</summary>
    [Test]
    public async Task IsMadeFromAllicinAndWeaker()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var beaker = Beaker(map, ("Allicin", 5), ("Ethanol", 5), ("Inaprovaline", 5));
            Assert.That(Solutions.TryGetSolution(beaker, "beaker", out _, out var mixed), Is.True);
            Assert.That(mixed!.GetTotalPrototypeQuantity(Second), Is.EqualTo(FixedPoint2.New(10)));
            Assert.That(Strength(Second), Is.GreaterThan(0f).And.LessThan(Strength(First)));
        });
    }

    /// <summary>It brings down the infection of someone allergic to spaceacillin without setting the allergy off.</summary>
    [Test]
    public async Task TreatsAnAllergicPatient()
    {
        var map = await CreateTestMap();
        EntityUid body = default, wound = default;
        var before = 0f;
        await Server.WaitAssertion(() =>
        {
            (body, wound) = Infected(map, WolfmedInfectionStage.Spreading);
            SEntMan.EnsureComponent<WGAllergyComponent>(body).Allergens.Add(First);
            before = SEntMan.GetComponent<WolfmedInfectionComponent>(wound).Progress;
            Assert.That(SEntMan.System<BloodstreamSystem>().TryAddToChemicals(body, new Solution(Second, 10)), Is.True);
        });

        await RunSeconds(15);
        await Server.WaitAssertion(() =>
        {
            var after = SEntMan.TryGetComponent(wound, out WolfmedInfectionComponent? left) ? left.Progress : 0f;
            Assert.That(after, Is.LessThan(before - 5f), "the infection didn't come down.");
            Assert.That(SEntMan.System<WGAllergySystem>().GetStage(body), Is.EqualTo(WGAllergyStage.None));
        });
    }

    /// <summary>The pod doses it, and one antibiotic at its safe line waits even though the other, not loaded, has room.</summary>
    [TestCase(Second, false)]
    [TestCase(First, true)]
    public async Task ThePodGivesWhatIsLoaded(string reagent, bool full)
    {
        var map = await CreateTestMap();
        Entity<AutodocComponent> pod = default;
        EntityUid body = default;
        var autodoc = SEntMan.System<AutodocSystem>();
        await Server.WaitAssertion(() =>
        {
            SEntMan.EnsureComponent<Content.Server._Mono.Cleanup.CleanupImmuneComponent>(map.Grid);
            var uid = SEntMan.SpawnAttachedTo("WGTestSecondAntibioticPod", map.GridCoords);
            pod = (uid, SEntMan.GetComponent<AutodocComponent>(uid));
            Assert.That(SEntMan.System<ItemSlotsSystem>()
                .TryInsert(uid, AutodocComponent.ReservoirSlotIds[0], Beaker(map, (reagent, 50)), null), Is.True);
            (body, _) = Infected(map, WolfmedInfectionStage.Septic); // a lesser one is gone before the pod is looked at
            if (full)
                SEntMan.System<BloodstreamSystem>().TryAddToChemicals(body, new Solution(reagent, 24));
            Assert.That(autodoc.TryInsert(pod, body), Is.True);
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(autodoc.IsPowered(pod), Is.True, "Precondition: the pod has no power.");
            autodoc.ScheduleAntibiotics(pod, body);
        });
        await RunSeconds(3);

        await Server.WaitAssertion(() =>
        {
            var voice = SEntMan.GetComponent<AutodocComponent>(pod).VoiceEvents;
            var given = SEntMan.GetComponent<WolfmedAutodocAntibioticComponent>(pod).Given;
            Assert.That(given, full ? Is.Zero : Is.GreaterThan(0f));
            Assert.That(autodoc.AntibioticsRunning(pod), Is.True, "the course stopped.");
            Assert.That(voice.GetValueOrDefault(AutodocVoiceEvent.Antibiotics), Is.EqualTo(1),
                "the pod started the course over and over.");
        });
    }

    private float Strength(string reagent)
    {
        return SProtoMan.Index<ReagentPrototype>(reagent).Metabolisms!["Medicine"].Effects
            .OfType<WolfmedTreatInfection>().Single().Units;
    }

    private EntityUid Beaker(TestMapData map, params (string Reagent, int Units)[] contents)
    {
        var beaker = SEntMan.SpawnAttachedTo("WGTestAntibioticBeaker", map.GridCoords);
        Assert.That(Solutions.TryGetSolution(beaker, "beaker", out var solution, out _), Is.True);
        foreach (var (reagent, units) in contents)
        {
            Assert.That(Solutions.TryAddReagent(solution!.Value, reagent, units, out _), Is.True);
        }

        return beaker;
    }

    /// <summary>A human with a cut in the chest that is infected this badly.</summary>
    private (EntityUid Body, EntityUid Wound) Infected(TestMapData map, WolfmedInfectionStage stage)
    {
        var body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
        SEntMan.System<DamageableSystem>().TryChangeDamage(body, new DamageSpecifier(SProtoMan.Index(Slash), 20),
            origin: null, targetPart: TargetBodyPart.Torso);
        var torso = SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(body, BodyPartType.Torso).Single().Id;
        var wound = SEntMan.System<WoundSystem>().GetWounds(torso).First().Owner;
        Infection.Contaminate(wound);
        for (var batch = 0; batch < 600 && Infection.GetStage(wound) < stage; batch++)
        {
            Infection.Update(5f);
        }

        Assert.That(Infection.GetStage(wound), Is.EqualTo(stage));
        return (body, wound);
    }
}
