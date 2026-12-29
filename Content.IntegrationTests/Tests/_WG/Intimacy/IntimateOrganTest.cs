using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Intimacy;
using Content.Client.Popups;
using Content.Server._WG.InnateOrgans;
using Content.Server._WG.Scents;
using Content.IntegrationTests.Tests._WG.Scents;
using Content.Server._WG.Intimacy;
using Content.Server._WG.MeridianTraits.Hemophage;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Shared._Shitmed.Body.Components;
using Content.Shared._WG.Augments;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Profile;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Intimacy;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Content.Shared.Standing;
using Content.Shared.Temperature.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Content.Shared.Damage;
using Content.Shared.Movement.Components;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using static Content.IntegrationTests.Tests._WG.Genitals.GenitalTestHelpers;

namespace Content.IntegrationTests.Tests._WG.Intimacy;

/// <summary>Picked organs in private interactions: what they unlock, what blocks them and which opt-ins they need.</summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class IntimateOrganTest : IntimacySceneTest
{
    private static readonly string[] Everything = { "WGIntimacy", "WGReproduction", "WGEggCarrying", "WGAphrodisiacs", "WGPheromones" };

    private static WGOrganPick Pick(string option, WGAugmentPlace host, string drug = null) =>
        new(option, host, drug == null ? null : new Dictionary<string, string> { ["aphrodisiac"] = drug });

    /// <summary>Changes what the player opted in to. That rebuilds the anatomy from organs, which this body has none of.</summary>
    private void Consents(params string[] toggles)
    {
        GrantConsent(Em, Target, toggles);
        SetMirror(Em, Target, vagina: new GenitalOrganState { Shape = VaginaHuman, Step = 1 });
    }

    private void Give(params WGOrganPick[] picks) => Em.System<InnateOrganSystem>().SetPicks(Source, picks);

    private bool Can(string action)
    {
        ProtoId<IntimacyActionPrototype> id = action;
        return Sessions.Available(Source, Target, Pair.Server.ResolveDependency<IPrototypeManager>().Index(id));
    }

    private float InBlood(string reagent)
    {
        var name = Em.GetComponent<BloodstreamComponent>(Target).ChemicalSolutionName;
        return Em.System<SharedSolutionContainerSystem>().TryGetSolution(Target, name, out _, out var blood)
            ? blood.GetTotalPrototypeQuantity(reagent).Float() : 0;
    }

    private Task KeepAlive() => Pair.Server.WaitPost(() =>
    {
        foreach (var body in new[] { Source, Target })
        {
            Em.EnsureComponent<BreathingImmunityComponent>(body);
            Em.EnsureComponent<PressureImmunityComponent>(body);
            Em.EnsureComponent<TemperatureImmunityComponent>(body);
        }
    });

    private void Enable()
    {
        Cfg.SetCVar(WolfgateCVars.IntimacyAphrodisiacsEnabled, true);
        Cfg.SetCVar(WolfgateCVars.IntimacyOvipositionEnabled, true);
    }

    private async Task Restore() => await Pair.Server.WaitPost(() =>
    {
        Cfg.SetCVar(WolfgateCVars.IntimacyAphrodisiacsEnabled, false);
        Cfg.SetCVar(WolfgateCVars.IntimacyOvipositionEnabled, false);
    });

    private Task Play(SceneSetup setup, Func<Task> scene) => Run(setup, async () =>
    {
        await Pair.Server.WaitPost(Enable);
        try
        {
            await KeepAlive();
            await scene();
        }
        finally
        {
            await Restore();
        }
    });

    [Test]
    public Task OrgansUnlockActions() => Play(new SceneSetup(), () => Pair.Server.WaitAssertion(() =>
    {
        var actions = Pair.Server.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<IntimacyActionPrototype>()
            .Where(action => action.Organ != InteractionOrgan.None).ToArray();
        // Eyes work through their own action, not a scene.
        Assert.That(actions.Select(action => action.Organ).Distinct(),
            Is.EquivalentTo(Enum.GetValues<InteractionOrgan>().Except([InteractionOrgan.None, InteractionOrgan.Gaze])));
        Assert.That(actions.Where(action => Can(action.ID)), Is.Empty, "None of them works without its organ.");

        var inventory = Em.System<InventorySystem>();
        var markings = Em.GetComponent<HumanoidAppearanceComponent>(Source).MarkingSet.Markings;
        markings.Remove(MarkingCategories.Tail);
        Give(Pick("WGPrehensileTail", WGAugmentSlot.Chest), Pick("WGTailMaw", WGAugmentSlot.Chest), Pick("WGLongTongue", WGAugmentSlot.Head));
        Assert.That(Can("WGGraspVaginal"), Is.False, "It has no tail.");
        Assert.That(Can("WGMawVulva"), Is.False, "It has no tail.");
        markings[MarkingCategories.Tail] = new() { new Marking("CatTail", 1) };
        Assert.That(Can("WGGraspVaginal"), Is.True);
        Assert.That(Can("WGMawVulva"), Is.True);
        Assert.That(Can("WGTongueVaginal"), Is.True);
        Assert.That(Can("WGOvipositorVaginal"), Is.False);

        var mask = Em.SpawnAttachedTo("ClothingMaskGas", Player.Map.GridCoords);
        Assert.That(inventory.TryEquip(Source, mask, "mask", silent: true, force: true), Is.True);
        Assert.That(Can("WGTongueVaginal"), Is.False, "A mask covers the mouth.");
        Assert.That(Can("WGMawVulva"), Is.True);
        Assert.That(inventory.TryUnequip(Source, "mask", silent: true, force: true), Is.True);

        var tongue = Em.System<SharedBodySystem>().GetBodyOrgans(Source).Single(organ => organ.Component.SlotId == "wg_innate_lingual").Id;
        Assert.That(Em.System<SharedBodySystem>().RemoveOrgan(tongue), Is.True);
        Assert.That(Can("WGTongueVaginal"), Is.False, "It was cut out.");
        Give();
        Assert.That(actions.Where(action => Can(action.ID)), Is.Empty);
    }));

    [TestCase("WGRoseglow", "WGSunbright")]
    [TestCase("WGSunbright", "WGRoseglow")]
    public Task GlandDosesOnce(string drug, string other) => Play(new SceneSetup(), async () =>
    {
        await Pair.Server.WaitAssertion(() =>
        {
            Give(Pick("WGAphrodisiacGland", WGAugmentSlot.Head, drug));
            Assert.That(Can("WGDoseKiss"), Is.False, "The partner didn't turn on Aphrodisiacs.");
            Consents(Everything);
            Assert.That(Can("WGDoseKiss"), Is.True);
            Assert.That(Can("WGDoseSting"), Is.False, "It is in the head.");
        });
        await PartnerSends(IntimacyCommand.Start, "WGDoseKiss");
        await Pair.RunTicksSync(Second * 5);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(InBlood(drug), Is.InRange(3f, 4f), "One dose, however long it goes on.");
            Assert.That(InBlood(other), Is.Zero);
            Consents("WGIntimacy");
        });
        var revision = Panel.Revision;
        await WaitFor(() => Panel.Revision > revision, "withdrawn consent");
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Can("WGDoseKiss"), Is.False);
            var organs = Em.System<IntimateOrganSystem>();
            Assert.That(organs.TryDose(Source, Target), Is.True);
            Assert.That(organs.TryDose(Source, Target), Is.True);
            Assert.That(organs.TryDose(Source, Target), Is.False, "It holds three.");
        });
    });

    /// <summary>Lull only works on a partner who opted in, leaves them limp but in the scene, and ends with their consent.</summary>
    [Test]
    public Task LullMakesLimp() => Play(new SceneSetup(), async () =>
    {
        await Pair.Server.WaitAssertion(() =>
        {
            Give(Pick("WGAphrodisiacGland", WGAugmentSlot.Head, "WGLull"));
            Assert.That(Can("WGDoseKiss"), Is.False, "The partner didn't turn on Aphrodisiacs.");
            Em.System<IntimateOrganSystem>().TryDose(Source, Target);
        });
        await Pair.RunTicksSync(Second * 3);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(InBlood("WGLull"), Is.GreaterThan(3f));
            Assert.That(Em.HasComponent<WGGlandLulledComponent>(Target), Is.False, "It does nothing without the toggle.");
            Consents(Everything);
        });
        await Pair.RunTicksSync(Second * 4);
        await PartnerSends(IntimacyCommand.Start, "WGDoseKiss");
        await Pair.RunTicksSync(Second * 64);
        var blocker = Em.System<ActionBlockerSystem>();
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Em.GetComponent<WGGlandLulledComponent>(Target).Limp, Is.True);
            Assert.That(blocker.CanMove(Target), Is.False);
            Assert.That(blocker.CanAttack(Target), Is.False);
            Assert.That(blocker.CanInteract(Target, null), Is.False);
            Assert.That(Em.System<StandingStateSystem>().IsDown(Target), Is.True);
            Assert.That(Em.System<StandingStateSystem>().Stand(Target), Is.False);
            Assert.That(Can("WGNeckKiss"), Is.True, "The scene goes on.");
        });
        await Pair.Client.WaitAssertion(() => Assert.That(Pair.Client.System<LullOverlaySystem>().Strength, Is.GreaterThan(0.5f)));
        await Pair.Server.WaitPost(() => Consents("WGIntimacy"));
        await Pair.RunTicksSync(Second * 2);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Em.HasComponent<WGGlandLulledComponent>(Target), Is.False);
            Assert.That(blocker.CanMove(Target), Is.True);
        });
    });

    /// <summary>The gland's action doses without a session, but only who opted in, and they can step away from it.</summary>
    [Test]
    public Task DoseActionNeedsConsent() => Play(new SceneSetup(), async () =>
    {
        WGDoseGlandComponent gland = null;
        await Pair.Server.WaitAssertion(() =>
        {
            Give(Pick("WGAphrodisiacGland", WGAugmentSlot.Head, "WGRoseglow"));
            Consents("WGIntimacy");
            gland = Em.GetComponent<WGDoseGlandComponent>(Gland());
            Assert.That(Em.EntityExists(gland.ActionEntity), Is.True);
            Dose();
        });
        await Pair.RunTicksSync(Second * 3);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(gland.Doses, Is.EqualTo(gland.Capacity), "The player didn't turn on Aphrodisiacs.");
            Consents(Everything);
            Dose();
        });
        await Pair.RunTicksSync(Second);
        var transform = Em.System<SharedTransformSystem>();
        await Pair.Server.WaitPost(() => transform.SetLocalPosition(Target, Em.GetComponent<TransformComponent>(Target).LocalPosition + new Vector2(2, 0)));
        await Pair.RunTicksSync(Second * 2);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(gland.Doses, Is.EqualTo(gland.Capacity), "They stepped away.");
            transform.SetLocalPosition(Target, Em.GetComponent<TransformComponent>(Target).LocalPosition - new Vector2(2, 0));
            Dose();
        });
        await Pair.RunTicksSync(Second * 3);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(gland.Doses, Is.EqualTo(gland.Capacity - 1));
            Assert.That(InBlood("WGRoseglow"), Is.GreaterThan(3f));
            Cfg.SetCVar(WolfgateCVars.IntimacyAphrodisiacsEnabled, false);
            Dose();
        });
        await Pair.RunTicksSync(Second * 3);
        await Pair.Server.WaitAssertion(() => Assert.That(gland.Doses, Is.EqualTo(gland.Capacity - 1), "The server turned it off."));
    });

    private EntityUid Gland() =>
        Em.GetComponent<WGIntimateOrgansComponent>(Source).Organs.Single(organ => Em.HasComponent<WGDoseGlandComponent>(organ));

    private void Dose() => Em.EventBus.RaiseLocalEvent(Gland(), new WGDoseActionEvent { Performer = Source, Target = Target });

    private float BloodIn(EntityUid body)
    {
        var name = Em.GetComponent<BloodstreamComponent>(body).BloodSolutionName;
        return Em.System<SharedSolutionContainerSystem>().TryGetSolution(body, name, out _, out var blood) ? blood.Volume.Float() : 0;
    }

    /// <summary>A hemophage drinks from a partner who opted in, and stops well before it does harm.</summary>
    [Test]
    public Task HemophageDrinks() => Play(new SceneSetup(), async () =>
    {
        await Pair.Server.WaitPost(() => Give(Pick("WGHemophageTumor", WGAugmentSlot.Chest)));
        await Pair.RunTicksSync(Second * 2);
        var full = 0f;
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Can("WGFangsNeck"), Is.False, "The partner didn't turn on Blood drinking.");
            Consents("WGIntimacy", "WGBloodPlay");
            Assert.That(Can("WGFangsNeck"), Is.True);
            Assert.That(Can("WGFangsOfferNeck"), Is.False, "The partner has no fangs to offer it to.");

            var offer = Pair.Server.ResolveDependency<IPrototypeManager>().Index<IntimacyActionPrototype>("WGFangsOfferNeck");
            GrantConsent(Em, Source, "WGIntimacy");
            Assert.That(Sessions.Available(Target, Source, offer), Is.False, "The hemophage didn't turn on Blood drinking.");
            GrantConsent(Em, Source, "WGIntimacy", "WGBloodPlay");
            Assert.That(Sessions.Available(Target, Source, offer), Is.True);
            full = BloodIn(Target);
        });
        await PartnerSends(IntimacyCommand.Start, "WGFangsNeck");
        await Pair.RunTicksSync(Second * 5);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(full - BloodIn(Target), Is.InRange(5f, 9f), "One sip.");
            Assert.That(Em.HasComponent<WGBiteMarkComponent>(Target), Is.True);

            var hemophages = Em.System<WGHemophageSystem>();
            for (var i = 0; i < 9; i++)
            {
                Assert.That(hemophages.Sip(Source, Target, 0.25f), Is.EqualTo(WGSip.Drank));
            }

            Assert.That(BloodIn(Target) / full, Is.LessThan(0.82f), "Nothing stops it.");
        });
        await PartnerSends(IntimacyCommand.Settle);
        await Pair.RunTicksSync(Second * 2);
        await PartnerSends(IntimacyCommand.Start, "WGFangsWrist");
        var warning = string.Empty;
        await Pair.Client.WaitPost(() => warning = Pair.Client.ResolveDependency<ILocalizationManager>().GetString("wg-intimacy-blood-low-1-donor"));
        await WaitFor(() => Pair.Client.System<PopupSystem>().WorldLabels.Any(label => label.Text == warning), "the donor's warning");
    });

    /// <summary>An ovipositor at the groin is covered by clothes; one in a tail needs the tail instead.</summary>
    [Test]
    public Task OvipositorGoesInTail() => Play(new SceneSetup(), () => Pair.Server.WaitAssertion(() =>
    {
        var inventory = Em.System<InventorySystem>();
        var markings = Em.GetComponent<HumanoidAppearanceComponent>(Source).MarkingSet.Markings;
        markings.Remove(MarkingCategories.Tail);
        var clothes = Em.SpawnAttachedTo("ClothingUniformJumpsuitColorGrey", Player.Map.GridCoords);

        Give(Pick("WGOvipositor", WGAugmentSlot.Chest));
        Assert.That(Can("WGOvipositorVaginal"), Is.True);
        Assert.That(inventory.TryEquip(Source, clothes, "jumpsuit", silent: true, force: true), Is.True);
        Assert.That(Can("WGOvipositorVaginal"), Is.False, "Clothes cover the groin.");

        Give(new WGOrganPick("WGOvipositor", WGAugmentSlot.Chest, new Dictionary<string, string> { ["ovipositor"] = "Tail" }));
        Assert.That(Can("WGOvipositorVaginal"), Is.False, "It has no tail.");
        markings[MarkingCategories.Tail] = new() { new Marking("CatTail", 1) };
        Assert.That(Can("WGOvipositorVaginal"), Is.True, "Clothes don't cover a tail.");
    }));

    [Test]
    public Task ClutchNeedsTimeAndConsent() => Play(new SceneSetup { Reproduction = true, PlayerConsent = new[] { "WGIntimacy", "WGReproduction" },
        PartnerConsent = new[] { "WGIntimacy", "WGReproduction" } }, async () =>
    {
        await Pair.Server.WaitAssertion(() =>
        {
            Give(Pick("WGOvipositor", WGAugmentSlot.Chest));
            Assert.That(Can("WGOvipositorVaginal"), Is.True);
            Assert.That(Can("WGLayVaginal"), Is.False, "Pregnancy attempts alone don't allow it.");
            Consents(Everything);
            Assert.That(Em.GetComponent<GenitalsComponent>(Target).Womb, Is.False);
            Assert.That(Can("WGLayVaginal"), Is.True, "It needs no womb.");
            Em.GetComponent<GenitalsComponent>(Source).SourceProfile = GenitalProfile.Empty.WithEggCount(7, 9).WithEggSize(EggSize.Large);
        });
        await PartnerSends(IntimacyCommand.Start, "WGLayVaginal");
        await Pair.RunTicksSync(Second * 10);
        await PartnerSends(IntimacyCommand.Settle);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Em.GetComponent<PrivatePregnancyComponent>(Target).Remaining, Is.InRange(2, 5), "Only those already in stay.");
            Assert.That(Can("WGLayVaginal"), Is.False, "It was cut short, and that is the clutch.");
            Em.System<ReproductionSystem>().Clear(Target);
        });

        await Pair.RunTicksSync(Second * 2);
        await PartnerSends(IntimacyCommand.Start, "WGLayVaginal");
        await Pair.RunTicksSync(Second * 22);
        var eggs = 0;
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Em.TryGetComponent<PrivatePregnancyComponent>(Target, out var clutch), Is.True);
            eggs = clutch!.Remaining;
            Assert.That(eggs, Is.InRange(7, 9), "It goes by the settings of whoever laid it.");
            Assert.That(Em.GetComponent<PregnancyStageComponent>(Target).Fullness, Is.EqualTo(3), "They are large eggs.");
            Assert.That(Can("WGLayVaginal"), Is.False, "One clutch at a time.");
            Em.RemoveComponent<GenitalsComponent>(Target);
            clutch.NextEgg = TimeSpan.Zero;
        });
        await Pair.RunTicksSync(Second * 2);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Em.GetComponent<PrivatePregnancyComponent>(Target).Remaining, Is.EqualTo(eggs - 1),
                "A body without anatomy still lays them.");
            Consents("WGIntimacy", "WGReproduction");
        });
        await Pair.RunTicksSync(Second * 2);
        await Pair.Server.WaitAssertion(() => Assert.That(Em.HasComponent<PrivatePregnancyComponent>(Target), Is.False, "Consent ended it."));
    });

    private static readonly string[] Breeding = { "WGIntimacy", "WGReproduction" };

    private Task Entranced(int depth) => Pair.Server.WaitAssertion(() =>
    {
        Assert.That(Em.System<HypnosisSystem>().TryEntrance(Eyes(), Source, Target), Is.True);
        Em.GetComponent<WGEntrancedComponent>(Target).Held = WGEntrancedComponent.Depths[depth].After;
    });

    /// <summary>A climax with an ovipositor inside leaves a whole clutch, only if it was chosen.</summary>
    [Test]
    public Task ClimaxLaysClutch([Values] bool chosen) => Play(new SceneSetup { Reproduction = true, ClimaxSeconds = 2, PartnerConsent = Breeding }, async () =>
    {
        await Pair.Server.WaitPost(() =>
        {
            Give(Pick("WGOvipositor", WGAugmentSlot.Chest));
            Consents(Everything);
            Em.GetComponent<GenitalsComponent>(Source).SourceProfile = GenitalProfile.Empty.WithEggCount(5, 5);
        });
        await PartnerSends(IntimacyCommand.Start, "WGOvipositorVaginal");
        if (chosen)
            await Post(new IntimacyRequest(Panel.Revision, IntimacyCommand.SetFinish, finish: new InteractionFinish(IntimacyCommand.FinishEggs)));
        await Pair.RunTicksSync(Second * 2);
        await Pair.Client.WaitAssertion(() => Assert.That(Find<Control>("PartnerPlans").Visible, Is.EqualTo(chosen), "The partner is warned."));
        await Pair.Server.WaitPost(() => Sessions.Pleasure(Source)!.Adjust(10000));
        await Pair.RunTicksSync(Second * 5);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(ArousalOf(Source), Is.LessThan(100));
            Assert.That(Em.TryGetComponent<PrivatePregnancyComponent>(Target, out var clutch), Is.EqualTo(chosen));
            if (chosen)
                Assert.That(clutch!.Remaining, Is.EqualTo(5));
        });
    });

    /// <summary>A carrier pushes eggs out. A partner may help only with eggs they know of.</summary>
    [Test]
    public Task EggsComeOut([Values] bool laidByPartner) => Play(new SceneSetup { Reproduction = true, PartnerConsent = Breeding }, async () =>
    {
        await Pair.Server.WaitAssertion(() =>
        {
            Consents(Everything);
            Assert.That(Can("WGEggHelp"), Is.False, "There are none.");
            Em.GetComponent<GenitalsComponent>(Source).SourceProfile = GenitalProfile.Empty.WithEggCount(2, 2);
            Assert.That(Em.System<ReproductionSystem>().Implant(Source, Target), Is.True);
            if (!laidByPartner)
                Em.GetComponent<PrivatePregnancyComponent>(Target).LaidBy = null;
            Assert.That(Can("WGEggHelp"), Is.EqualTo(laidByPartner), "Nobody learns of them this way.");
        });
        if (laidByPartner)
            await PartnerSends(IntimacyCommand.Start, "WGEggHelp");
        else
            await PlayerSends(IntimacyCommand.Start, "WGEggPush");
        await Pair.RunTicksSync(Second * 17);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Em.HasComponent<PrivatePregnancyComponent>(Target), Is.False);
            var eggs = 0;
            var query = Em.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out var meta))
            {
                if (meta.EntityPrototype?.ID == "WGInertEgg")
                    eggs++;
            }
            Assert.That(eggs, Is.EqualTo(2));
        });
    });

    /// <summary>What a producer gland makes ends up in the partner's stomach.</summary>
    [Test]
    public Task GlandFeedsPartner() => Play(new SceneSetup(), async () =>
    {
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Can("WGNurseOffer"), Is.False);
            Give(new WGOrganPick("WGProducerGland", WGAugmentSlot.Chest, new Dictionary<string, string> { ["product"] = "Silk" }));
            var skin = Pair.Server.ResolveDependency<IPrototypeManager>().Index<IntimacyActionPrototype>("WGNurseSkin");
            Assert.That(Sessions.Available(Target, Source, skin), Is.False, "Silk is no drink.");
            Give(new WGOrganPick("WGProducerGland", WGAugmentSlot.Chest, new Dictionary<string, string> { ["product"] = "Honey" }));
            Assert.That(Sessions.Available(Target, Source, skin), Is.True);
        });
        await PlayerSends(IntimacyCommand.Start, "WGNurseSkin");
        await Pair.RunTicksSync(Second * 7);
        await Pair.Server.WaitAssertion(() =>
        {
            var honey = 0f;
            foreach (var stomach in Em.System<SharedBodySystem>().GetBodyOrganEntityComps<StomachComponent>((Target, null)))
            {
                if (Em.System<SharedSolutionContainerSystem>().TryGetSolution(stomach.Owner, "stomach", out _, out var contents))
                    honey += contents.GetTotalPrototypeQuantity("Honey").Float();
            }
            Assert.That(honey, Is.InRange(2f, 4.1f));
        });
    });

    /// <summary>Orders need a trance, take a deep one, and end when the entranced player snaps out.</summary>
    [Test]
    public Task OrdersNeedTrance() => Play(new SceneSetup { Continuity = true, ClimaxSeconds = 1 }, async () =>
    {
        Task Order(TranceOrder order) => PartnerSends(new IntimacyRequest(Panel.Revision, IntimacyCommand.Order, order: order));
        await Pair.Server.WaitPost(() =>
        {
            Give(Pick("WGHypnoticEyes", WGAugmentSlot.Head));
            Consents("WGIntimacy", "WGHypnosis");
            Arousal.SetArousal((Target, Em.GetComponent<GenitalsComponent>(Target)), 80);
        });
        await PartnerSends(IntimacyCommand.Start, Contact);
        await Rejects(new IntimacyRequest(Panel.Revision, IntimacyCommand.Order, order: TranceOrder.Still), "They aren't under.");
        await Entranced(1);
        await Pair.RunTicksSync(Second);
        await Order(TranceOrder.Still);
        await Pair.Server.WaitAssertion(() => Assert.That(Em.GetComponent<MovementSpeedModifierComponent>(Target).CurrentSprintSpeed, Is.Zero));
        await Pair.RunTicksSync(Second * 5);
        await Rejects(new IntimacyRequest(Panel.Revision, IntimacyCommand.Order, order: TranceOrder.Come), "They aren't deep enough.");
        await Order(TranceOrder.Hold);
        await Pair.Server.WaitPost(() => Sessions.Pleasure(Target)!.Adjust(10000));
        await Pair.RunTicksSync(Second * 5);
        await Pair.Server.WaitAssertion(() => Assert.That(Sessions.Pleasure(Target)!.Value, Is.EqualTo(100), "They were told not to."));
        await Order(TranceOrder.Come);
        await Pair.Server.WaitAssertion(() => Assert.That(Sessions.Pleasure(Target)!.Value, Is.LessThan(50)));
        await Pair.RunTicksSync(Second * 5);
        await Order(TranceOrder.Hold);
        await Pair.Server.WaitPost(() =>
        {
            Em.EventBus.RaiseLocalEvent(Target, new WGSnapOutAlertEvent());
        });
        await WaitFor(() => !Find<Control>("PartnerPlans").Visible, "the end of the order");
        await Pair.Server.WaitAssertion(() => Assert.That(Em.GetComponent<MovementSpeedModifierComponent>(Target).CurrentSprintSpeed, Is.Positive, "Snapping out ends it."));
    });

    /// <summary>A tail works beside the main action, except on the part that is taken, and either player can end it.</summary>
    [Test]
    public Task TailWorksBeside() => Play(new SceneSetup { Continuity = true }, async () =>
    {
        await Pair.Server.WaitPost(() =>
        {
            Give(Pick("WGPrehensileTail", WGAugmentSlot.Chest));
            Em.GetComponent<HumanoidAppearanceComponent>(Source).MarkingSet.Markings[MarkingCategories.Tail] = new() { new Marking("CatTail", 1) };
        });
        await PartnerSends(IntimacyCommand.Start, Contact);
        await Pair.RunTicksSync(Second * 3);
        await Rejects(new IntimacyRequest(Panel.Revision, IntimacyCommand.StartSide, "WGGraspVaginal"), "It is taken.");
        await Rejects(new IntimacyRequest(Panel.Revision, IntimacyCommand.StartSide, "WGKiss"), "A tail can't.");
        await PartnerSends(IntimacyCommand.StartSide, "WGGraspAnal");
        await Pair.RunTicksSync(Second);
        await Pair.Client.WaitAssertion(() => Assert.That(Find<Button>("StopSide").Visible, Is.True));
        await PlayerSends(IntimacyCommand.StopSide);
        await Pair.Client.WaitAssertion(() => Assert.That(Panel.Revision, Is.GreaterThan(0)));
    });

    /// <summary>Feet have to be bare, and a species has either feet or paws.</summary>
    [Test]
    public Task FeetAndSilk() => Play(new SceneSetup(), () => Pair.Server.WaitAssertion(() =>
    {
        var inventory = Em.System<InventorySystem>();
        var skin = Em.GetComponent<HumanoidAppearanceComponent>(Source);
        Assert.That(Can("WGFootVulva"), Is.True);
        Assert.That(Can("WGPawVulva"), Is.False);
        skin.Species = "Vulpkanin";
        Assert.That(Can("WGFootVulva"), Is.False);
        Assert.That(Can("WGPawVulva"), Is.True);
        var shoes = Em.SpawnAttachedTo("ClothingShoesColorBlack", Player.Map.GridCoords);
        Assert.That(inventory.TryEquip(Source, shoes, "shoes", silent: true, force: true), Is.True);
        Assert.That(Can("WGPawVulva"), Is.False);

        Assert.That(Can("WGWebFuckVaginal"), Is.False);
        Em.AddComponent<WGWebbedComponent>(Target);
        Assert.That(Can("WGWebFuckVaginal"), Is.True);
        Em.RemoveComponent<WGWebbedComponent>(Target);
    }));

    [Test]
    public Task PheromonesNeedConsent() => Play(new SceneSetup(), async () =>
    {
        async Task Release()
        {
            await Pair.Server.WaitPost(() =>
            {
                var gland = Em.System<SharedBodySystem>().GetBodyOrgans(Source).Single(organ => organ.Component.SlotId == "wg_innate_musk").Id;
                Em.EventBus.RaiseLocalEvent(gland, new WGReleasePheromonesActionEvent { Performer = Source });
            });
            await Pair.RunTicksSync(Second * 8);
        }

        await Pair.Server.WaitPost(() =>
        {
            BodyScentTest.Fill(Pair, Player.Map.MapUid);
            Give(Pick("WGPheromoneGland", WGAugmentSlot.Chest));
            Arousal.SetArousal((Target, Em.GetComponent<GenitalsComponent>(Target)), 0);
        });
        await Release();
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(ArousalOf(Target), Is.Zero, "The player didn't turn on Pheromones.");
            Assert.That(Can("WGMuskRub"), Is.False);
            Consents(Everything);
            Assert.That(Can("WGMuskRub"), Is.True);
        });
        await Release();
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(ArousalOf(Target), Is.InRange(3, 6));
            Arousal.SetArousal((Target, Em.GetComponent<GenitalsComponent>(Target)), 49);
        });
        await Release();
        await Pair.Server.WaitAssertion(() => Assert.That(ArousalOf(Target), Is.EqualTo(50), "A scent goes no further."));

        ProtoId<IntimacyActionPrototype> breathe = "WGMuskBreathe";
        bool Breathes() => Sessions.Available(Target, Source, Pair.Server.ResolveDependency<IPrototypeManager>().Index(breathe));
        var inventory = Em.System<InventorySystem>();
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Breathes(), Is.True);
            Assert.That(inventory.TryEquip(Target, Em.SpawnAttachedTo("ClothingMaskGas", Player.Map.GridCoords), "mask", force: true), Is.True);
            Assert.That(Breathes(), Is.False);
            Arousal.SetArousal((Target, Em.GetComponent<GenitalsComponent>(Target)), 0);
        });
        await Release();
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(ArousalOf(Target), Is.Zero, "Nothing gets through a mask.");
            Assert.That(inventory.TryUnequip(Target, "mask", force: true), Is.True);
        });
    });

    /// <summary>Rubbing a scent on a partner leaves it on them, unless the session is discreet.</summary>
    [Test]
    public Task RubbedScentClings([Values] bool discreet) => Play(new SceneSetup(), async () =>
    {
        await Pair.Server.WaitPost(() =>
        {
            Give(Pick("WGPheromoneGland", WGAugmentSlot.Chest));
            Consents(Everything);
        });
        if (discreet)
            await PartnerSends(IntimacyCommand.Discreet);
        await PartnerSends(IntimacyCommand.Start, "WGMuskRub");
        await Pair.RunTicksSync(Second * 4);
        await Pair.Server.WaitAssertion(() => Assert.That(Em.System<WGBodyScentSystem>().Level(Target, "WGScentMusk"),
            discreet ? Is.Zero : Is.GreaterThan(0.4f)));
    });

    private Entity<WGHypnoticEyesComponent> Eyes()
    {
        var eyes = Em.System<SharedBodySystem>().GetBodyOrgans(Source).Single(organ => organ.Component.SlotId == "wg_innate_gaze").Id;
        return (eyes, Em.GetComponent<WGHypnoticEyesComponent>(eyes));
    }

    /// <summary>A trance deepens, carries suggestions, survives a moment out of sight and ends when let go.</summary>
    [Test]
    public Task TranceDeepensUntilReleased() => Play(new SceneSetup(), async () =>
    {
        var hypnosis = Em.System<HypnosisSystem>();
        var transform = Em.System<SharedTransformSystem>();
        await KeepAlive();
        await Pair.Server.WaitAssertion(() =>
        {
            Give(Pick("WGHypnoticEyes", WGAugmentSlot.Head));
            Consents("WGIntimacy", "WGHypnosis");
            Assert.That(hypnosis.Suggest(Eyes(), Source, "Sleep"), Is.False, "Nobody is under.");
            Assert.That(hypnosis.TryEntrance(Eyes(), Source, Target), Is.True);
            Assert.That(hypnosis.Suggest(Eyes(), Source, "Sit [bold]down"), Is.True);
            Trance().Held = TimeSpan.FromMinutes(1);
            transform.SetMapCoordinates(Source, transform.GetMapCoordinates(Source).Offset(new Vector2(1, 0)));
            transform.SetWorldRotation(Target, Toward() + Math.PI);
        });
        await Pair.RunTicksSync(Second);
        await Pair.Client.WaitAssertion(() => Assert.That(LinesWith(FormattedMessage.EscapeText("Sit [bold]down")), Is.EqualTo(1)));
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Trance().Depth, Is.EqualTo(1));
            Assert.That(Math.Abs(Angle.ShortestDistance(transform.GetWorldRotation(Target), Toward()).Degrees), Is.LessThan(5), "They turn to the hypnotist.");
            Trance().Held = TimeSpan.FromHours(2);
        });
        await Pair.RunTicksSync(Second * 2);
        var home = transform.GetMapCoordinates(Source);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Trance().Depth, Is.EqualTo(2), "It has no time limit.");
            transform.SetMapCoordinates(Source, home.Offset(new Vector2(12, 0)));
        });
        await Pair.RunTicksSync(Second * 2);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Trance().Apart, Is.Not.Null);
            Assert.That(hypnosis.Suggest(Eyes(), Source, "Sleep"), Is.False, "They are out of sight.");
            transform.SetMapCoordinates(Source, home);
        });
        await Pair.RunTicksSync(Second * 2);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Trance().Apart, Is.Null);
            Em.EventBus.RaiseLocalEvent(Eyes(), new WGHypnotizeActionEvent { Performer = Source, Target = Target });
            Assert.That(Em.HasComponent<WGEntrancedComponent>(Target), Is.False);
            Assert.That(hypnosis.TryEntrance(Eyes(), Source, Target), Is.True, "Letting go needs no rest.");
            transform.SetMapCoordinates(Source, home.Offset(new Vector2(12, 0)));
            Trance().Grace = TimeSpan.FromSeconds(1);
        });
        await Pair.RunTicksSync(Second * 3);
        await Pair.Server.WaitAssertion(() => Assert.That(Em.HasComponent<WGEntrancedComponent>(Target), Is.False));

        Angle Toward() => (transform.GetWorldPosition(Source) - transform.GetWorldPosition(Target)).ToWorldAngle();

        WGEntrancedComponent Trance() => Em.GetComponent<WGEntrancedComponent>(Target);
    });

    /// <summary>Eyes catch someone three tiles away, measured between the bodies, and hold them for ten, and for a minute out of reach (suggestion 2758).</summary>
    [Test]
    public Task TranceReach() => Play(new SceneSetup(), async () =>
    {
        var hypnosis = Em.System<HypnosisSystem>();
        var transform = Em.System<SharedTransformSystem>();
        var home = transform.GetMapCoordinates(Target);
        await Pair.Server.WaitAssertion(() =>
        {
            Give(Pick("WGHypnoticEyes", WGAugmentSlot.Head));
            Consents("WGIntimacy", "WGHypnosis");
            var action = Pair.Server.ResolveDependency<IPrototypeManager>().Index<EntityPrototype>("WGActionHypnotize");
            Assert.That(action.TryComp<EntityTargetActionComponent>(out var target, Em.ComponentFactory), Is.True);
            Assert.That(target!.Range, Is.EqualTo(Eyes().Comp.Range), "The action reaches as far as the gaze.");
            transform.SetMapCoordinates(Source, home.Offset(new Vector2(4.5f, 0)));
            Assert.That(hypnosis.TryEntrance(Eyes(), Source, Target), Is.False, "Too far to start.");
            transform.SetMapCoordinates(Source, home.Offset(new Vector2(3.2f, 0)));
            Assert.That(hypnosis.TryEntrance(Eyes(), Source, Target), Is.True);
            transform.SetMapCoordinates(Source, home.Offset(new Vector2(9.5f, 0)));
        });
        await Pair.RunTicksSync(Second * 2);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Trance().Apart, Is.Null, "Within reach.");
            transform.SetMapCoordinates(Source, home.Offset(new Vector2(12, 0)));
        });
        await Pair.RunTicksSync(Second * 2);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Trance().Apart, Is.Not.Null, "Out of reach.");
            Trance().Apart -= TimeSpan.FromSeconds(50);
        });
        await Pair.RunTicksSync(Second * 2);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Em.HasComponent<WGEntrancedComponent>(Target), Is.True, "It holds for a minute.");
            Trance().Apart -= TimeSpan.FromSeconds(10);
        });
        await Pair.RunTicksSync(Second * 2);
        await Pair.Server.WaitAssertion(() => Assert.That(Em.HasComponent<WGEntrancedComponent>(Target), Is.False));

        WGEntrancedComponent Trance() => Em.GetComponent<WGEntrancedComponent>(Target);
    });

    /// <summary>Every line of every depth exists.</summary>
    [Test]
    public Task TranceHasItsLines() => Play(new SceneSetup(), () => Pair.Server.WaitAssertion(() =>
    {
        for (var depth = 0; depth < WGEntrancedComponent.Depths.Length; depth++)
        {
            Assert.That(Loc.HasString($"wg-hypnosis-examine-{depth}"), Is.True);
            for (var line = 0; line < 4; line++)
                Assert.That(Loc.HasString($"wg-hypnosis-line-{depth}-{line}"), Is.True);
        }
    }));

    /// <summary>Hypnotic eyes need the partner's own opt-in, and let go the moment they want out or are hurt.</summary>
    [Test]
    public Task HypnosisNeedsConsent() => Play(new SceneSetup(), async () =>
    {
        var hypnosis = Em.System<HypnosisSystem>();
        await Pair.Server.WaitAssertion(() =>
        {
            Give(Pick("WGHypnoticEyes", WGAugmentSlot.Head));
            Arousal.SetArousal((Target, Em.GetComponent<GenitalsComponent>(Target)), 0);
            Assert.That(hypnosis.TryEntrance(Eyes(), Source, Target), Is.False, "The player didn't turn on Hypnosis.");
            Consents("WGIntimacy", "WGHypnosis");
            var speed = Em.GetComponent<MovementSpeedModifierComponent>(Target).CurrentSprintSpeed;
            Assert.That(hypnosis.TryEntrance(Eyes(), Source, Target), Is.True);
            Assert.That(Em.GetComponent<MovementSpeedModifierComponent>(Target).CurrentSprintSpeed, Is.EqualTo(speed * 0.5f).Within(0.01));
        });
        await Pair.RunTicksSync(Second * 7);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(ArousalOf(Target), Is.EqualTo(1));
            Em.EventBus.RaiseLocalEvent(Target, new WGSnapOutAlertEvent());
            Assert.That(Em.HasComponent<WGEntrancedComponent>(Target), Is.False);
            Assert.That(hypnosis.TryEntrance(Eyes(), Source, Target), Is.False, "They said no.");

            Eyes().Comp.RestUntil.Clear();
            Assert.That(hypnosis.TryEntrance(Eyes(), Source, Target), Is.True);
            var damage = new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } };
            Em.System<DamageableSystem>().TryChangeDamage(Target, damage, true);
            Assert.That(Em.HasComponent<WGEntrancedComponent>(Target), Is.False, "A hit breaks it.");

            Assert.That(hypnosis.TryEntrance(Eyes(), Source, Target), Is.True);
            Consents("WGIntimacy");
        });
        await Pair.RunTicksSync(Second * 2);
        await Pair.Server.WaitAssertion(() => Assert.That(Em.HasComponent<WGEntrancedComponent>(Target), Is.False, "Consent ended it."));
    });

    [Test]
    public Task SwitchedOffServerBuildsNone() => Play(new SceneSetup(), () => Pair.Server.WaitAssertion(() =>
    {
        Cfg.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, false);
        Give(Pick("WGTailMaw", WGAugmentSlot.Chest));
        Assert.That(Em.HasComponent<WGIntimateOrgansComponent>(Source), Is.False);
    }));
}
