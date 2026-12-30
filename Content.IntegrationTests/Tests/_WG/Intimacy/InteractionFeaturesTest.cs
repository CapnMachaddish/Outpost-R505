using System;
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Liquids;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._WG.Intimacy;
using Content.Server._WG.Liquids;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Profile;
using Content.Shared._WG.Intimacy;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Content.Shared.Verbs;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using InteractionOverlay = Content.Client._WG.Intimacy.InteractionOverlay;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using static Content.IntegrationTests.Tests._WG.Genitals.GenitalTestHelpers;
using ClientPanel = Content.Client._WG.Intimacy.IntimacySystem;

namespace Content.IntegrationTests.Tests._WG.Intimacy;

/// <summary>Exercise the catalogue, crafting, consent and chemical transfers on a connected body.</summary>
[TestFixture]
public sealed class InteractionFeaturesTest
{
    [TestCase("exposure")]
    [TestCase("garment")]
    [TestCase("coating")]
    [TestCase("catalogue")]
    [TestCase("equipment")]
    [TestCase("fluids")]
    [TestCase("motion")]
    [TestCase("audio")]
    [TestCase("pleasure")]
    [TestCase("automatic")]
    public async Task PersonalInteraction(string scenario)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var panel = pair.Client.EntMan.System<ClientPanel>();
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var body = player.Body;
        var cfg = server.CfgMan;
        var sessions = em.System<IntimacySystem>();
        var fluids = em.System<IntimacyFluidSystem>();
        var hands = em.System<SharedHandsSystem>();
        var inventory = em.System<InventorySystem>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var loc = server.ResolveDependency<ILocalizationManager>();
        var flags = new[]
        {
            WolfgateCVars.IntimacyEnabled, WolfgateCVars.IntimacyPositions, WolfgateCVars.IntimacyEquipment,
            WolfgateCVars.IntimacyClimaxEnabled, WolfgateCVars.IntimacyFluids, WolfgateCVars.IntimacyLeaks,
        };
        EntityUid Spawn(string id) => em.SpawnAttachedTo(id, player.Map.GridCoords);
        IntimacyActionPrototype Action(string id) => prototypes.Index<IntimacyActionPrototype>(id);

        async Task Command(IntimacyCommand command, string action = null)
        {
            var revision = panel.Revision;
            await server.WaitPost(() => sessions.Handle(player.Session, new IntimacyRequest(revision, command, action,
                pace: InteractionPace.Quick, intensity: InteractionIntensity.Strong)));
            await GenitalConsentTestHelpers.WaitFor(pair, () => panel.Revision > revision, command.ToString());
        }

        try
        {
            await server.WaitPost(() =>
            {
                // Vacuum injuries can put fresh blood on the sprite during the wash checks.
                if (scenario is "coating" or "motion")
                    em.System<AtmosphereSystem>().SetMapAtmosphere(player.Map.MapUid, false, WolfmedScenario.Air());
                foreach (var flag in flags)
                    cfg.SetCVar(flag, true);
            });
            await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, "WGIntimacy", "WGIntimacyGear",
                "WGIntimacyFluids", "WGIntimacyLeaks", "WGIntimacyVoice");
            await server.WaitAssertion(() =>
            {
                SetMirror(em, body, penis: new GenitalOrganState { Shape = PenisHuman, Step = 1, LengthCm = 15 },
                    testicles: new GenitalOrganState { Step = 4 });
                var verbs = em.System<SharedVerbSystem>();
                verbs.ExecuteVerb(verbs.GetLocalVerbs(body, body, typeof(InteractionVerb))
                    .Single(v => v.Text == loc.GetString("wg-intimacy-self")), body, body);
            });
            await GenitalConsentTestHelpers.WaitFor(pair, () => panel.IsOpen, "private panel");
            if (scenario == "exposure")
            {
                var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
                await server.WaitAssertion(() =>
                {
                    SetMirror(em, body, penis: new GenitalOrganState { Shape = PenisHuman, Step = 1 },
                        vagina: new GenitalOrganState { Shape = VaginaHuman, Step = 1 });
                    Assert.That(inventory.TryEquip(body, Spawn("ClothingUniformJumpsuitColorGrey"), "jumpsuit", silent: true), Is.True);
                    Assert.That(sessions.Available(body, body, Action("WGManualShaft")), Is.False);
                });
                await pair.RunTicksSync(16);
                await pair.Client.WaitAssertion(() =>
                    WGButtonTestInput.Click(IntimacyTest.Find<ContainerButton>(ui, "TabAnatomy")));
                await pair.RunTicksSync(2);
                await pair.Client.WaitAssertion(() =>
                {
                    var row = IntimacyTest.Find<PanelContainer>(ui, "ExposurePenis");
                    Assert.That(row.VisibleInTree, Is.True);
                    WGButtonTestInput.Click(row.FindControl<Button>("ThroughButton"));
                });
                await GenitalConsentTestHelpers.WaitFor(pair,
                    () => em.GetComponent<GenitalsComponent>(body).Visibility.Get(GenitalSlot.Penis) == GenitalVisibility.ShowThroughClothing,
                    "exposed through clothing");
                await server.WaitAssertion(() =>
                    Assert.That(sessions.Available(body, body, Action("WGManualVulva")), Is.False));
                await pair.RunTicksSync(72);
                await pair.Client.WaitAssertion(() =>
                    WGButtonTestInput.Click(IntimacyTest.Find<ContainerButton>(ui, "TabActions")));
                await pair.RunTicksSync(2);
                await pair.Client.WaitAssertion(() =>
                {
                    Assert.That(IntimacyTest.Find<ContainerButton>(ui, "WGManualShaft").VisibleInTree, Is.True);
                    WGButtonTestInput.Click(IntimacyTest.Find<ContainerButton>(ui, "TabAnatomy"));
                });
                await pair.RunTicksSync(2);
                await pair.Client.WaitAssertion(() =>
                    WGButtonTestInput.Click(IntimacyTest.Find<PanelContainer>(ui, "ExposurePenis").FindControl<Button>("HiddenButton")));
                await GenitalConsentTestHelpers.WaitFor(pair,
                    () => em.GetComponent<GenitalsComponent>(body).Visibility.Get(GenitalSlot.Penis) == GenitalVisibility.AlwaysHidden,
                    "hidden anatomy");
                await server.WaitAssertion(() =>
                {
                    Assert.That(inventory.TryUnequip(body, "jumpsuit", silent: true), Is.True);
                    Assert.That(sessions.Available(body, body, Action("WGManualShaft")), Is.False);
                });
            }

            if (scenario == "coating")
            {
                var coatings = em.System<WGCoatingSystem>();
                NetEntity net = default;
                await server.WaitAssertion(() =>
                {
                    net = em.GetNetEntity(body);
                    Assert.That(fluids.Deposit(body, body, false, discreet: true), Is.True);
                    Assert.That(fluids.Deposit(body, body, false, face: true), Is.True);
                    Assert.That(em.HasComponent<WGCoatingComponent>(body), Is.False);
                });

                async Task Check(bool local, bool blood)
                {
                    await pair.RunTicksSync(96);
                    await server.WaitAssertion(() =>
                    {
                        Assert.That(fluids.VisibleStain(body, false) != null, Is.EqualTo(local), "torso on server");
                        Assert.That(fluids.VisibleStain(body, true) != null, Is.EqualTo(local), "face on server");
                        var coating = em.GetComponentOrNull<WGCoatingComponent>(body);
                        Assert.That(coating != null, Is.EqualTo(blood), $"public mark on server: {coating?.Visible}");
                    });
                    await pair.Client.WaitAssertion(() =>
                    {
                        var client = pair.Client.EntMan;
                        var uid = client.GetEntity(net);
                        var sprite = client.GetComponent<SpriteComponent>(uid);
                        Assert.That(client.HasComponent<WGCoatingComponent>(uid), Is.EqualTo(blood), "blood on client");
                        Assert.That(client.System<WGCoatingVisualsSystem>().HasLocalStains(uid), Is.EqualTo(local), "private on client");
                        Assert.That(client.System<SpriteSystem>().GetPostShaders(sprite).Count(pass => pass.Id == "WGCoating"),
                            Is.EqualTo(local || blood ? 1 : 0), "shared shader count");
                        if (blood)
                            Assert.That(client.GetComponent<WGCoatingComponent>(uid).Visible.Finish, Is.EqualTo(WGFinish.Blood));
                    });
                }

                await Check(true, false);
                await server.WaitPost(() => coatings.Stain(body, Color.Red, WGFinish.Blood, 0.4f, "Blood"));
                await Check(true, true);
                await server.WaitPost(() => coatings.Wash(body));
                await Check(true, false);
                await server.WaitPost(() => coatings.Stain(body, Color.Red, WGFinish.Blood, 0.4f, "Blood"));
                await Check(true, true);
                await server.WaitPost(() => fluids.Wash(body));
                await Check(false, true);
                await server.WaitAssertion(() =>
                {
                    coatings.Wash(body);
                    Assert.That(em.HasComponent<WGCoatingComponent>(body), Is.False, "blood immediately after washing");
                });
                await Check(false, false);
            }

            if (scenario == "garment")
            {
                await server.WaitAssertion(() =>
                {
                    var suit = Spawn("ClothingUniformJumpsuitColorGrey");
                    Assert.That(fluids.Deposit(body, body, false, discreet: true), Is.True);
                    Assert.That(fluids.VisibleStain(body, false)?.Discreet, Is.True);
                    Assert.That(inventory.TryEquip(body, suit, "jumpsuit", silent: true), Is.True);
                    Assert.That(fluids.VisibleStain(body, false), Is.Null);
                    Assert.That(fluids.Deposit(body, body, false, discreet: false), Is.True);
                    Assert.That(fluids.VisibleStain(body, false)?.Discreet, Is.False);
                    Assert.That(inventory.TryUnequip(body, "jumpsuit", silent: true), Is.True);
                    Assert.That(fluids.VisibleStain(body, false)?.Discreet, Is.True);
                    fluids.Wash(body);
                    Assert.That(fluids.VisibleStain(body, false), Is.Null);
                    Assert.That(inventory.TryEquip(body, suit, "jumpsuit", silent: true), Is.True);
                    Assert.That(fluids.VisibleStain(body, false)?.Discreet, Is.False);
                    Assert.That(fluids.Handle(body, IntimacyCommand.Wipe), Is.True);
                    Assert.That(fluids.VisibleStain(body, false), Is.Null);

                    var mask = Spawn("ClothingMaskGas");
                    Assert.That(inventory.TryEquip(body, mask, "mask", silent: true), Is.True);
                    Assert.That(fluids.Deposit(body, body, false, face: true), Is.True);
                    Assert.That(fluids.VisibleStain(body, true), Is.Not.Null);
                    Assert.That(inventory.TryUnequip(body, "mask", silent: true), Is.True);
                    Assert.That(fluids.VisibleStain(body, true), Is.Null);
                    fluids.Wash(mask);
                    Assert.That(inventory.TryEquip(body, mask, "mask", silent: true), Is.True);
                    Assert.That(fluids.VisibleStain(body, true), Is.Null);
                });
            }

            if (scenario == "catalogue")
            {
                await server.WaitAssertion(() =>
                {
                    var all = prototypes.EnumeratePrototypes<IntimacyActionPrototype>().ToArray();
                    Assert.That(all.Length, Is.InRange(200, 240));
                    Assert.That(all.Count(a => a.SpeciesAction), Is.GreaterThanOrEqualTo(30));
                    Assert.That(all.Count(a => a.Group == IntimacyGroup.Aftercare), Is.GreaterThanOrEqualTo(6));
                    Assert.That(all.Where(a => a.Stance != PairPose.Free).Select(a => a.Stance).Distinct().Count(),
                        Is.EqualTo(Enum.GetValues<PairPose>().Length - 1));
                    Assert.That(all.Count(a => a.Solo), Is.GreaterThanOrEqualTo(15));
                    Assert.That(all.Select(a => a.Style).Distinct().Count(), Is.EqualTo(Enum.GetValues<InteractionStyle>().Length));
                    Assert.That(IntimacySystem.EarMarking("ScreenHeart"), Is.False);
                    Assert.That(IntimacySystem.EarMarking("EarringsDropLeft"), Is.False);
                    Assert.That(IntimacySystem.EarMarking("FelinidEarsBasic"), Is.True);
                    Assert.That(IntimacySystem.EarMarking("EarsFox"), Is.True);
                    Assert.That(Action("WGKiss").Sound, Is.EqualTo(InteractionSound.Kiss));
                    Assert.That(Action("WGManualVulva").Sound, Is.EqualTo(InteractionSound.Slick));
                    Assert.That(Action("WGWandContact").Sound, Is.EqualTo(InteractionSound.Motor));
                    Assert.That(Action("WGBulletPulse").Sound, Is.EqualTo(InteractionSound.Motor));
                    Assert.That(Action("WGBellDance").Sound, Is.EqualTo(InteractionSound.Chime));
                    Assert.That(Action("WGBrushGroin").Sound, Is.EqualTo(InteractionSound.Brush));
                    Assert.That(Action("WGPaddleBeat").Sound, Is.EqualTo(InteractionSound.Spank));
                    Assert.That(Action("WGFloggerTrace").Sound, Is.EqualTo(InteractionSound.Brush));
                    Assert.That(Action("WGFloggerSnap").Sound, Is.EqualTo(InteractionSound.Lash));
                    Assert.That(Action("WGWingWrap").Sound, Is.EqualTo(InteractionSound.Wings));
                    Assert.That(Action("WGGelRipple").Sound, Is.EqualTo(InteractionSound.Gel));
                    Assert.That(Action("WGLinkPads").Sound, Is.EqualTo(InteractionSound.Link));
                    Assert.That(Action("WGMandibleClick").Sound, Is.EqualTo(InteractionSound.Click));
                    Assert.That(Action("WGHornMeet").Sound, Is.EqualTo(InteractionSound.Tap));
                    Assert.That(Action("WGRollerPress").Sound, Is.EqualTo(InteractionSound.Rub));
                    Assert.That(Action("WGProbeAnal").Sound, Is.EqualTo(InteractionSound.Pulse));
                    Assert.That(Action("WGAnalFinger").Sound, Is.EqualTo(InteractionSound.Pulse));
                    Assert.That(Action("WGGrind").Sound, Is.EqualTo(InteractionSound.Grind));
                    Assert.That(Action("WGReceiveOral").Sound, Is.EqualTo(InteractionSound.Oral));
                    Assert.That(Action("WGRideVaginal").Sound, Is.EqualTo(InteractionSound.Inner));
                    foreach (var action in all)
                    {
                        Assert.That(action.Interval(InteractionPace.Slow), Is.GreaterThan(action.Interval(InteractionPace.Steady)), action.ID);
                        Assert.That(action.Interval(InteractionPace.Quick), Is.LessThan(action.Interval(InteractionPace.Steady)), action.ID);
                        Assert.That(loc.GetString(action.Name), Is.Not.Empty);
                        var description = loc.GetString($"wg-intimacy-describe-{action.ID}",
                            ("actor", "Alex"), ("target", "Taylor"), ("whose", "Taylor's"));
                        Assert.That(description, Does.Contain("Alex"), action.ID);
                        Assert.That(loc.GetString($"wg-intimacy-reaction-{action.Style}"), Is.Not.Empty);
                    }
                    Assert.That(all.Select(a => a.Flavor).Distinct().Count(), Is.EqualTo(Enum.GetValues<InteractionFlavor>().Length));
                    foreach (var flavor in all.DistinctBy(a => a.Flavor))
                    {
                        var lines = Enum.GetValues<InteractionPace>().SelectMany(p => Enum.GetValues<InteractionIntensity>()
                            .Select(i => loc.GetString(flavor.MannerKey(p, i)))).ToArray();
                        Assert.That(lines, Is.Unique, flavor.Flavor.ToString());
                        Assert.That(lines, Has.None.StartsWith("wg-intimacy-"), flavor.Flavor.ToString());
                    }
                    var friendly = all.Where(a => a.Group == IntimacyGroup.Friendly).ToArray();
                    Assert.That(friendly.Select(a => a.ID), Does.Contain("WGHug").And.Contain("WGHeadpat"));
                    Assert.That(friendly.All(a => a is { Gain: 0, Intimate: false, Tunable: true }), Is.True);
                    foreach (var pose in Enum.GetValues<PartnerHold>().Where(p => p != PartnerHold.None))
                    {
                        foreach (var verb in new[] { "pose", "release" })
                            Assert.That(loc.GetString($"wg-intimacy-{verb}-{pose}", ("actor", "Alex"), ("target", "Taylor")),
                                Does.Contain("Alex").And.Contain("Taylor"), pose.ToString());
                    }
                    foreach (var kind in Enum.GetValues<InteractionGear>())
                    {
                        if (kind == InteractionGear.None)
                            continue;
                        var item = Spawn($"WGInteraction{kind}");
                        Assert.That(em.GetComponent<WGInteractionGearComponent>(item).Kind, Is.EqualTo(kind));
                        if (kind == InteractionGear.Bell)
                        {
                            Assert.That(inventory.TryEquip(body, item, "neck", silent: true), Is.True);
                            Assert.That(sessions.Available(body, body, Action("WGBellDance")), Is.True);
                            Assert.That(inventory.TryUnequip(body, "neck", silent: true), Is.True);
                        }
                    }
                    var second = GenitalConsentTestHelpers.SpawnPresentAdult(em, player.Map.GridCoords);
                    SetMirror(em, second, vagina: new GenitalOrganState { Shape = VaginaHuman, Step = 1 });
                    Assert.That(sessions.Available(second, body, Action("WGRideVaginal")), Is.True);
                    Assert.That(sessions.Available(body, second, Action("WGRideVaginal")), Is.False);
                    Assert.That(sessions.Available(body, second, Action("WGLapDance")), Is.False);
                    Assert.That(sessions.Available(body, body, Action("WGTailStroke")), Is.False);
                    var markings = em.GetComponent<HumanoidAppearanceComponent>(body).MarkingSet.Markings;
                    markings[MarkingCategories.Tail] = new() { new Marking("CatTail", 1) };
                    Assert.That(sessions.Available(body, body, Action("WGTailStroke")), Is.True);
                    markings[MarkingCategories.Tail] = new() { new Marking("MothWingsDefault", 1) };
                    Assert.That(sessions.Available(body, body, Action("WGTailStroke")), Is.False);
                    Assert.That(sessions.Available(body, body, Action("WGWingMassage")), Is.True);
                    markings[MarkingCategories.Special] = new() { new Marking("CatEars", 1) };
                    Assert.That(sessions.Available(body, body, Action("WGEarRub")), Is.True);
                    Assert.That(sessions.Available(body, body, Action("WGAntennaBrush")), Is.False);
                    Assert.That(sessions.Available(body, body, Action("WGEarScratch")), Is.False);
                    cfg.SetCVar(WolfgateCVars.IntimacySpecies, true);
                    Assert.That(sessions.Available(body, body, Action("WGEarScratch")), Is.True);
                    markings[MarkingCategories.HeadTop] = new() { new Marking("MothAntennasClassicAspen", 1) };
                    Assert.That(sessions.Available(body, body, Action("WGAntennaBrush")), Is.True);
                    Assert.That(sessions.Available(body, body, Action("WGHornPolish")), Is.False);
                    markings[MarkingCategories.HeadTop] = new() { new Marking("LizardHornsAngler", 1) };
                    Assert.That(sessions.Available(body, body, Action("WGHornPolish")), Is.True);
                    var hidden = em.GetComponent<HumanoidAppearanceComponent>(body).PermanentlyHidden;
                    hidden.Add(HumanoidVisualLayers.HeadTop);
                    Assert.That(sessions.Available(body, body, Action("WGHornPolish")), Is.False);
                    hidden.Remove(HumanoidVisualLayers.HeadTop);
                    markings.Remove(MarkingCategories.HeadTop);
                    Assert.That(sessions.Available(body, body, Action("WGBreathe")), Is.False);
                    cfg.SetCVar(WolfgateCVars.IntimacyContinuity, true);
                    Assert.That(sessions.Available(body, body, Action("WGBreathe")), Is.True);
                    cfg.SetCVar(WolfgateCVars.IntimacyPairing, true);
                    Assert.That(sessions.Fits(body, second, PairPose.Facing), Is.True);
                    Assert.That(sessions.Fits(body, second, PairPose.Lap), Is.False);
                    Assert.That(sessions.Fits(body, body, PairPose.Embrace), Is.False);
                    cfg.SetCVar(WolfgateCVars.IntimacySpecies, false);
                    cfg.SetCVar(WolfgateCVars.IntimacyContinuity, false);
                    cfg.SetCVar(WolfgateCVars.IntimacyPairing, false);
                    markings.Remove(MarkingCategories.Special);
                    markings.Remove(MarkingCategories.Tail);
                    Assert.That(sessions.Available(body, body, Action("WGManualShaft")), Is.True);
                    Assert.That(sessions.Available(body, body, Action("WGManualVulva")), Is.False);
                });
            }
            if (scenario == "pleasure")
            {
                await server.WaitAssertion(() =>
                    Assert.That(em.System<Content.Shared._WG.Genitals.Systems.SharedArousalSystem>()
                        .SetArousal((body, em.GetComponent<GenitalsComponent>(body)), 100), Is.True));
                await Command(IntimacyCommand.Start, "WGManualShaft");
                var revision = panel.Revision;
                await server.WaitPost(() => sessions.Handle(player.Session, new IntimacyRequest(revision, IntimacyCommand.Climax)));
                await pair.RunTicksSync(server.Timing.TickRate * 2);
                Assert.That(panel.Revision, Is.EqualTo(revision));
                await server.WaitAssertion(() =>
                {
                    Assert.That(sessions.Pleasure(body)!.Value, Is.InRange(6, 24));
                    Assert.That(em.HasComponent<PrivateFluidComponent>(body), Is.False);
                });
                await Command(IntimacyCommand.Stop);
                var remaining = sessions.Pleasure(body)!.Value;
                await pair.RunTicksSync(server.Timing.TickRate * 2);
                await server.WaitAssertion(() => Assert.That(sessions.Pleasure(body)!.Value, Is.LessThan(remaining)));
            }
            if (scenario == "automatic")
            {
                await server.WaitAssertion(() =>
                    Assert.That(em.System<Content.Shared._WG.Genitals.Systems.SharedArousalSystem>()
                        .SetArousal((body, em.GetComponent<GenitalsComponent>(body)), 100), Is.True));
                await server.WaitPost(() => sessions.Pleasure(body)!.Adjust(9400));
                await Command(IntimacyCommand.Start, "WGManualShaft");
                await pair.RunTicksSync(server.Timing.TickRate / 2);
                await GenitalConsentTestHelpers.WaitFor(pair,
                    () => sessions.Pleasure(body)!.Value == 100, "contact reaching full pleasure");
                await pair.RunTicksSync(3);
                await pair.Client.WaitAssertion(() =>
                {
                    var ui = pair.Client.ResolveDependency<Robust.Client.UserInterface.IUserInterfaceManager>();
                    var label = IntimacyTest.Find<Robust.Client.UserInterface.Controls.Label>(ui, "ClimaxCountdown");
                    Assert.That(label.VisibleInTree, Is.True);
                    Assert.That(label.Text, Does.Contain("On my body"));
                    var vision = pair.Client.EntMan.System<Content.Client._WG.DisplayOptions.WGWorldEffectsSystem>();
                    panel.FrameUpdate(1f);
                    Assert.That(vision.Sample().Reach, Is.GreaterThan(0.9f));
                    Assert.That(vision.Sample().Focus, Is.GreaterThan(0.9f));
                    Assert.That(vision.Sample().Saturation, Is.Zero);
                    var config = pair.Client.CfgMan;
                    var reduced = Content.Shared.CCVar.CCVars.ReducedMotion;
                    try
                    {
                        config.SetCVar(reduced, true);
                        panel.FrameUpdate(0.01f);
                        Assert.That(vision.Sample().Active, Is.False);
                    }
                    finally
                    {
                        config.SetCVar(reduced, false);
                    }
                });
                await pair.RunTicksSync(server.Timing.TickRate * 9);
                await server.WaitAssertion(() => Assert.That(em.HasComponent<PrivateFluidComponent>(body), Is.False));
                await pair.RunTicksSync(server.Timing.TickRate * 2);
                await server.WaitAssertion(() =>
                {
                    var stain = em.GetComponent<PrivateFluidComponent>(body);
                    Assert.That(stain.BodyStain is { Clear: false }, Is.True);
                    Assert.That(stain.Internal.Volume.Int(), Is.Zero);
                    Assert.That(em.GetComponent<GenitalsComponent>(body).Arousal, Is.EqualTo(50));
                    Assert.That(sessions.Pleasure(body)!.Value, Is.Zero);
                });
                await pair.Client.WaitAssertion(() =>
                {
                    var vision = pair.Client.EntMan.System<Content.Client._WG.DisplayOptions.WGWorldEffectsSystem>();
                    panel.FrameUpdate(0.28f);
                    Assert.That(vision.Sample().Saturation, Is.GreaterThan(0));
                    panel.FrameUpdate(3f);
                    Assert.That(vision.Sample().Active, Is.False);
                });
            }
            if (scenario == "fluids")
            {
                await server.WaitAssertion(() =>
                {
                    var anatomy = em.GetComponent<GenitalsComponent>(body);
                    anatomy.SourceProfile = GenitalProfile.Empty.WithEjaculate(EjaculateType.Clear);
                    Assert.That(fluids.Deposit(body, body, true, ConceptionRoute.Anal), Is.True);
                    var fluid = em.GetComponent<PrivateFluidComponent>(body);
                    Assert.That(fluid.Internal.GetTotalPrototypeQuantity("WGClearFluid").Int(), Is.EqualTo(8));
                    Assert.That(fluids.Leak(body, fluid), Is.False);
                    fluid.NextLeak = TimeSpan.Zero;
                    Assert.That(fluids.Leak(body, fluid), Is.True);
                    Assert.That(fluid.Internal.Volume.Int(), Is.EqualTo(7));
                    Assert.That(fluids.Leak(body, fluid), Is.False);
                    Assert.That(fluids.Handle(body, IntimacyCommand.ReleaseFluid), Is.True);
                    anatomy.SourceProfile = GenitalProfile.Empty;
                    for (var i = 0; i < 8; i++)
                        Assert.That(fluids.Deposit(body, body, false, face: true, discreet: true), Is.True);
                    Assert.That(fluid.FaceStain?.Appearance(TimeSpan.Zero, false), Is.Null);
                    Assert.That(fluid.FaceStain?.Appearance(TimeSpan.Zero, true) is { Clear: false, Dry: false }, Is.True);
                    Assert.That(fluid.BodyStain?.Appearance(TimeSpan.MaxValue, false) is { Clear: true, Dry: true }, Is.True);
                    anatomy.SourceProfile = GenitalProfile.Empty.WithEjaculate(EjaculateType.Clear);
                    Assert.That(fluid.Internal.Volume.Int(), Is.Zero);
                    var view = new IntimacyView();
                    fluids.Describe(body, view);
                    Assert.That(view.CanWipe, Is.True);
                    Assert.That(view.CanReleaseFluid, Is.False);
                    Assert.That(fluids.Deposit(body, body, true, discreet: true), Is.True);
                    fluid.NextLeak = TimeSpan.Zero;
                    Assert.That(fluids.Leak(body, fluid), Is.False);
                    fluids.Wash(body);
                    Assert.That(fluid.Stained, Is.False);
                    Assert.That(fluid.Internal.Volume.Int(), Is.EqualTo(8));
                    var glass = Spawn("DrinkGlass");
                    Assert.That(fluids.TransferUnits(body, glass, true), Is.EqualTo(8));
                    Assert.That(em.System<SharedSolutionContainerSystem>().TryGetRefillableSolution(glass,
                        out _, out var solution), Is.True);
                    Assert.That(solution!.GetTotalPrototypeQuantity("WGClearFluid").Int(), Is.EqualTo(8));
                    cfg.SetCVar(WolfgateCVars.IntimacyFluids, false);
                    Assert.That(solution.Volume.Int(), Is.Zero);
                    Assert.That(em.HasComponent<PrivateFluidComponent>(body), Is.False);
                });
            }
            if (scenario == "equipment")
            {
                EntityUid key = default;
                EntityUid belt = default;
                await server.WaitAssertion(() =>
                {
                    key = Spawn("WGInteractionKey");
                    Assert.That(hands.TryPickupAnyHand(body, key), Is.True);
                    belt = Spawn("WGInteractionBelt");
                    Assert.That(inventory.TryEquip(body, belt, "belt", silent: true), Is.True);
                    Assert.That(em.System<InteractionGearSystem>().Locked(body), Is.False);
                });
                await Command(IntimacyCommand.Lock);
                await server.WaitAssertion(() =>
                {
                    Assert.That(em.System<InteractionGearSystem>().Locked(body), Is.True);
                    Assert.That(inventory.TryUnequip(body, "belt", silent: true), Is.False);
                    Assert.That(sessions.Available(body, body, Action("WGManualShaft")), Is.False);
                    Assert.That(hands.TryDrop(body, key), Is.True);
                    var wrong = Spawn("WGInteractionKey");
                    Assert.That(hands.TryPickupAnyHand(body, wrong), Is.True);
                    sessions.Handle(player.Session, new IntimacyRequest(panel.Revision, IntimacyCommand.Unlock));
                    Assert.That(em.System<InteractionGearSystem>().Locked(body), Is.True);
                    Assert.That(hands.TryDrop(body, wrong), Is.True);
                    Assert.That(hands.TryPickupAnyHand(body, key), Is.True);
                });
                await Command(IntimacyCommand.Unlock);
                await Command(IntimacyCommand.Lock);
                await server.WaitAssertion(() => Assert.That(hands.TryDrop(body, key), Is.True));
                await Command(IntimacyCommand.SafetyRelease);
                await server.WaitAssertion(() =>
                {
                    Assert.That(em.System<InteractionGearSystem>().Locked(body), Is.False);
                    Assert.That(inventory.TryUnequip(body, "belt", silent: true), Is.True);
                    cfg.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, false);
                });
                await pair.RunTicksSync(3);
                await server.WaitAssertion(() =>
                {
                    Assert.That(em.EntityExists(belt), Is.False);
                    Assert.That(em.EntityExists(key), Is.False);
                });
            }
            if (scenario == "audio")
            {
                var client = pair.Client;
                var played = new List<string>();
                void OnAudio(Entity<MetaDataComponent> ent)
                {
                    if (client.EntMan.TryGetComponent<AudioComponent>(ent.Owner, out var audio))
                        played.Add(audio.FileName);
                }

                await client.WaitPost(() => client.EntMan.EntityInitialized += OnAudio);
                try
                {
                    await Command(IntimacyCommand.Start, "WGManualShaft");
                    await client.WaitAssertion(() => Assert.That(played, Has.Some.StartsWith("/Audio/_WG/Intimacy/hand_")));
                    await Command(IntimacyCommand.Stop);
                    await pair.RunTicksSync(server.Timing.TickRate * 2 + 1);
                    await Command(IntimacyCommand.Discreet);
                    await client.WaitPost(played.Clear);
                    await Command(IntimacyCommand.Start, "WGManualShaft");
                    await pair.RunTicksSync(server.Timing.TickRate);
                    await client.WaitAssertion(() => Assert.That(played, Has.None.StartsWith("/Audio/_WG/Intimacy/hand_")));
                    await Command(IntimacyCommand.Stop);
                    await Command(IntimacyCommand.Discreet);

                    // Consecutive starts from the same endpoint must both play, even in one frame.
                    await server.WaitPost(() =>
                    {
                        var net = em.GetNetEntity(body);
                        foreach (var sound in new[] { InteractionSound.Motor, InteractionSound.Paddle, InteractionSound.Lash,
                                     InteractionSound.Brush, InteractionSound.Wings, InteractionSound.Gel, InteractionSound.Chime })
                            em.EntityNetManager!.SendSystemNetworkMessage(
                                new InteractionCue(net, net, InteractionEffect.Start, sound: sound), pair.Player!.Channel);
                    });
                    await pair.RunTicksSync(4);
                    await client.WaitAssertion(() =>
                    {
                        Assert.That(played, Does.Contain("/Audio/Machines/buzz-two.ogg"));
                        Assert.That(played, Does.Contain("/Audio/Effects/Emotes/clap-single.ogg"));
                        Assert.That(played, Does.Contain("/Audio/_WG/Fauna/CitadelRP/towelwhip.ogg"));
                        Assert.That(played, Does.Contain("/Audio/_NF/Items/Napkin/wipe.ogg"));
                        Assert.That(played, Does.Contain("/Audio/_Goobstation/Effects/moth_wings.ogg"));
                        Assert.That(played, Does.Contain("/Audio/Voice/Slime/slime_squish.ogg"));
                        Assert.That(played.Any(path => path.StartsWith("/Audio/Effects/Footsteps/bells", StringComparison.Ordinal)), Is.True);
                    });
                }
                finally
                {
                    await client.WaitPost(() => client.EntMan.EntityInitialized -= OnAudio);
                }
            }
            if (scenario == "motion")
            {
                EntityUid tool = default;
                await server.WaitAssertion(() =>
                {
                    Assert.That(sessions.Available(body, body, Action("WGWandContact")), Is.False);
                    tool = Spawn("WGInteractionWand");
                    Assert.That(hands.TryPickupAnyHand(body, tool), Is.True);
                    Assert.That(sessions.Available(body, body, Action("WGWandContact")), Is.True);
                });
                await Command(IntimacyCommand.Start, "WGWandContact");
                await pair.RunTicksSync(3);
                await pair.Client.WaitAssertion(() =>
                {
                    var effects = pair.Client.ResolveDependency<IOverlayManager>().GetOverlay<InteractionOverlay>();
                    Assert.That(effects.Cues.Any(c => c.Cue.Style == InteractionStyle.Buzz
                        && c.Cue.Effect == InteractionEffect.Start), Is.True);
                });
                await GenitalConsentTestHelpers.WaitFor(pair, () => em.GetComponent<GenitalsComponent>(body).Arousal > 0, "wand tick");
                var active = panel.Revision;
                await server.WaitAssertion(() =>
                {
                    Assert.That(em.System<StaminaSystem>().GetStaminaDamage(body), Is.GreaterThan(0));
                    Assert.That(hands.TryDrop(body, tool), Is.True);
                });
                await GenitalConsentTestHelpers.WaitFor(pair, () => panel.Revision > active, "tool removed");
                NetEntity net = default;
                await server.WaitAssertion(() =>
                {
                    net = em.GetNetEntity(body);
                    Assert.That(fluids.Deposit(body, body, false, face: true), Is.True);
                });
                await pair.RunTicksSync(76);
                await pair.Client.WaitAssertion(() =>
                {
                    var client = pair.Client.EntMan;
                    var sprite = client.GetComponent<SpriteComponent>(client.GetEntity(net));
                    Assert.That(client.System<SpriteSystem>().HasPostShader(sprite, "WGCoating"), Is.True);
                });
                await server.WaitPost(() => fluids.Wash(body));
                await pair.RunTicksSync(95);
                await pair.Client.WaitAssertion(() =>
                {
                    var client = pair.Client.EntMan;
                    var sprite = client.GetComponent<SpriteComponent>(client.GetEntity(net));
                    Assert.That(client.System<SpriteSystem>().HasPostShader(sprite, "WGCoating"), Is.False);
                });
            }
        }
        finally
        {
            await server.WaitPost(() =>
            {
                foreach (var flag in flags)
                    cfg.SetCVar(flag, false);
                cfg.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, true);
            });
        }
        await pair.CleanReturnAsync();
    }
}
