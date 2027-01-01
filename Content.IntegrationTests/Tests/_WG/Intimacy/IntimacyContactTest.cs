using Content.Server._WG.InnateOrgans;
using Content.Shared._WG.Augments;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Intimacy;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._WG.Intimacy;
using Content.Server._WG.Scents;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Intimacy;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.IdentityManagement;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using static Content.IntegrationTests.Tests._WG.Genitals.GenitalTestHelpers;

namespace Content.IntegrationTests.Tests._WG.Intimacy;

/// <summary>One paired action from start to finish: outcomes, deposits, attachment and everything that cuts it short.</summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class IntimacyContactTest : IntimacySceneTest
{
    private async Task Start()
    {
        await Pair.Server.WaitPost(() => Sessions.Pleasure(Source)!.Adjust(10000));
        await PartnerSends(IntimacyCommand.Start, Contact);
    }

    /// <summary>Finish as the partner, then check the attachment, the deposit and the cues the player received.</summary>
    private async Task Finish(IntimacyCommand command = IntimacyCommand.FinishInternal,
        ConceptionRoute route = ConceptionRoute.None, bool attaches = true, bool deposits = true, bool drips = true)
    {
        await PartnerSends(command, route: route);
        await Pair.Client.WaitAssertion(() =>
        {
            var cues = Effects().Cues.Select(c => c.Cue).ToArray();
            var external = command != IntimacyCommand.FinishInternal;
            Assert.That(cues.Count(c => c.Effect == InteractionEffect.Pour), Is.EqualTo(external ? 1 : 0));
            var dribbles = cues.Where(c => c.Effect == InteractionEffect.Dribble).ToArray();
            Assert.That(dribbles, Has.Length.EqualTo(drips && !external ? 1 : 0));
            if (dribbles.Length == 0)
                return;
            Assert.That(dribbles[0].Route, Is.EqualTo(route == ConceptionRoute.None ? ConceptionRoute.Vaginal : route));
            Assert.That(dribbles[0].Sound, Is.EqualTo(route is ConceptionRoute.Oral or ConceptionRoute.Maw
                ? InteractionSound.OralFinish : InteractionSound.InternalFinish));
        });
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Joined(), Is.EqualTo(attaches));
            Assert.That(Em.HasComponent<PrivatePregnancyComponent>(Target), Is.False);
            Assert.That(Em.HasComponent<PrivateFluidComponent>(Target), Is.EqualTo(deposits));
            Assert.That(Em.HasComponent<PrivateFluidComponent>(Source), Is.False);
        });
    }

    /// <summary>A tail maw can be finished and knotted in, but keeps nothing and never conceives.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public Task MawSwallows(bool fertile) => Run(new SceneSetup { Reproduction = fertile }, async () =>
    {
        await Pair.Server.WaitPost(() =>
        {
            Em.GetComponent<HumanoidAppearanceComponent>(Target).MarkingSet.Markings[MarkingCategories.Tail] = new() { new Marking("CatTail", 1) };
            Em.System<InnateOrganSystem>().SetPicks(Target, new[] { new WGOrganPick("WGTailMaw", WGAugmentSlot.Chest) });
            Sessions.Pleasure(Source)!.Adjust(10000);
        });
        await PartnerSends(IntimacyCommand.Start, "WGMawFuck");
        await Finish(route: ConceptionRoute.Maw, attaches: !fertile, deposits: false);
    });

    private InteractionOverlay Effects() =>
        Pair.Client.ResolveDependency<IOverlayManager>().GetOverlay<InteractionOverlay>();

    /// <summary>The deposit survives washing, spills on release and leaves the floor with the feature.</summary>
    private Task CheckDeposit(ConceptionRoute route = ConceptionRoute.Vaginal) => Pair.Server.WaitAssertion(() =>
    {
        Assert.That(Joined(), Is.False);
        Fluids.Wash(Target);
        var fluid = Em.GetComponent<PrivateFluidComponent>(Target);
        Assert.That(fluid.Routes, Is.EqualTo(route));
        Assert.That(fluid.Internal.Volume.Int(), Is.EqualTo(5));
        Assert.That(fluid.Internal.GetTotalPrototypeQuantity("WGCum").Int(), Is.EqualTo(5));
        Assert.That(Fluids.Handle(Target, IntimacyCommand.ReleaseFluid), Is.True);
        Assert.That(fluid.Routes, Is.EqualTo(ConceptionRoute.None));
        Assert.That(fluid.BodyStain is { Clear: false }, Is.True);
        Assert.That(fluid.Internal.Volume.Int(), Is.Zero);
        Assert.That(Fluids.Handle(Target, IntimacyCommand.Wipe), Is.True);
        Assert.That(Em.HasComponent<PrivateFluidComponent>(Target), Is.False);
        Assert.That(Fluids.FloorUnits(Source, spill: true), Is.EqualTo(5));

        var query = Em.EntityQueryEnumerator<SolutionComponent>();
        Solution spill = null;
        while (spill == null && query.MoveNext(out _, out var solution))
        {
            if (solution.Solution.GetTotalPrototypeQuantity("WGCum") > 0)
                spill = solution.Solution;
        }
        Assert.That(spill, Is.Not.Null);
        Assert.That(spill!.GetTotalPrototypeQuantity("WGCum").Int(), Is.EqualTo(5));
        spill.AddReagent("Water", 1);
        Cfg.SetCVar(WolfgateCVars.IntimacyFluids, false);
        Assert.That(spill.GetTotalPrototypeQuantity("WGCum").Int(), Is.Zero);
        Assert.That(spill.GetTotalPrototypeQuantity("Water").Int(), Is.EqualTo(1));
    });

    private Task CheckNothingLeft() => Pair.Server.WaitAssertion(() =>
    {
        Assert.That(Joined(), Is.False);
        Assert.That(Em.HasComponent<PrivateFluidComponent>(Target), Is.False);
    });

    [Test]
    public Task BoundaryBlocksTheRequest() => Run(new SceneSetup(), async () =>
    {
        await Pair.Client.WaitAssertion(() =>
        {
            ProtoId<ReagentPrototype> id = "WGCum";
            Assert.That(Pair.Client.ResolveDependency<IPrototypeManager>().Index(id).LocalizedName, Is.EqualTo("Cum"));
        });
        await Pair.RunTicksSync(3);
        await Pair.Client.WaitAssertion(() => WGButtonTestInput.Click(Find<ContainerButton>("TabBoundaries")));
        await Pair.RunTicksSync(2);
        var idle = Panel.Revision;
        await Pair.Client.WaitAssertion(() => WGButtonTestInput.Click(Find<CheckBox>("AllowInternal")));
        await WaitFor(() => Panel.Revision > idle, "blocking internal offers");
        await Rejects(new IntimacyRequest(Panel.Revision, IntimacyCommand.Start, Contact),
            "Direct requests must respect the recipient's boundary.");
        var blocked = Panel.Revision;
        await Pair.Client.WaitAssertion(() =>
        {
            var toggle = Find<CheckBox>("AllowInternal");
            Assert.That(toggle.Pressed, Is.False);
            WGButtonTestInput.Click(toggle);
        });
        await WaitFor(() => Panel.Revision > blocked, "allowing internal offers");
        await Rejects(new IntimacyRequest(Panel.Revision, IntimacyCommand.Start, Contact, pace: (InteractionPace) 255),
            "An undefined pace is not a request.");
        await Start();
        await Finish();
        await PlayerSends(IntimacyCommand.Stop);
        await CheckDeposit();
    });

    [TestCase(ConceptionRoute.Oral)]
    [TestCase(ConceptionRoute.Anal)]
    public Task ChosenRoute(ConceptionRoute route) => Run(new SceneSetup(), async () =>
    {
        await Start();
        await Rejects(new IntimacyRequest(Panel.Revision, IntimacyCommand.FinishInternal, route: ConceptionRoute.All),
            "Only one route at a time.");
        await Finish(route: route);
        await PlayerSends(IntimacyCommand.Stop);
        await CheckDeposit(route);
    });

    [Test]
    public Task NearbyEffectsNeedConsent() => Run(new SceneSetup(), () => Pair.Server.WaitAssertion(() =>
    {
        Assert.That(Sessions.NearbyViewer(Source, Target, Target), Is.False);
        GrantConsent(Em, Source, "WGIntimacy", "WGIntimacyFluids", "WGIntimacyNearby");
        Assert.That(Sessions.NearbyViewer(Source, Target, Target), Is.True);
    }));

    [Test]
    public Task WithoutFluidConsent() => Run(new SceneSetup { PartnerConsent = new[] { "WGIntimacy" } }, async () =>
    {
        await Start();
        await Finish(deposits: false, drips: false);
        await PlayerSends(IntimacyCommand.Stop);
        await CheckNothingLeft();
    });

    [Test]
    public Task SkippedAttachment() => Run(new SceneSetup(), async () =>
    {
        await Start();
        await PartnerSends(IntimacyCommand.ToggleKnot);
        await Finish(attaches: false);
        await CheckDeposit();
    });

    [Test]
    public Task DestinationOnFace() => Run(new SceneSetup(), async () =>
    {
        await Start();
        await Finish(IntimacyCommand.FinishFace, attaches: false);
        await Pair.Server.WaitAssertion(() =>
        {
            var fluid = Em.GetComponent<PrivateFluidComponent>(Target);
            Assert.That(fluid.FaceStain, Is.Not.Null);
            Assert.That(fluid.BodyStain, Is.Null);
            Assert.That(fluid.Internal.Volume.Int(), Is.Zero);
            Fluids.Wash(Target);
        });
        await CheckNothingLeft();
    });

    [Test]
    public Task DestinationOnBody() => Run(new SceneSetup { Continuity = true }, async () =>
    {
        await Start();
        // The clock stands still while paused.
        await PartnerSends(IntimacyCommand.Pause);
        await Pair.RunTicksSync(3);
        var held = 0f;
        await Pair.Client.WaitPost(() => held = Find<ProgressBar>("TimeLeft").Value);
        await Pair.RunTicksSync(Second * 4);
        await Pair.Client.WaitAssertion(() =>
            Assert.That(Find<ProgressBar>("TimeLeft").Value, Is.EqualTo(held).Within(0.2f)));
        await PartnerSends(IntimacyCommand.Resume);

        await Finish(IntimacyCommand.FinishExternal, attaches: false);
        await Pair.Server.WaitAssertion(() =>
        {
            var fluid = Em.GetComponent<PrivateFluidComponent>(Target);
            Assert.That(fluid.BodyStain, Is.Not.Null);
            Assert.That(fluid.FaceStain, Is.Null);
            Assert.That(fluid.Internal.Volume.Int(), Is.Zero);
            Assert.That(Fluids.Handle(Target, IntimacyCommand.Wipe), Is.True);
        });
        await CheckNothingLeft();
    });

    /// <summary>Sex leaves a scent on whoever opted in to it, and none after a discreet session.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public Task LingeringScent(bool discreet) => Run(new SceneSetup
    {
        PartnerConsent = new[] { "WGIntimacy", "WGIntimacyFluids", "WGIntimacyGear", "WGIntimateScents" },
    }, async () =>
    {
        if (discreet)
            await PartnerSends(IntimacyCommand.Discreet);
        await Start();
        await Finish(drips: !discreet);
        await Pair.Server.WaitAssertion(() =>
        {
            var scents = Em.System<WGBodyScentSystem>();
            Assert.That(scents.Level(Source, "WGScentSex"), discreet ? Is.Zero : Is.GreaterThan(0.4f));
            Assert.That(scents.Level(Target, "WGScentSex"), Is.Zero, "This player didn't opt in.");
        });
    });

    /// <summary>Without Repeat an action ends after a beat and its pleasure stays a while, but never cuts off a climax.</summary>
    [Test]
    public Task SingleActions() => Run(new SceneSetup(), async () =>
    {
        IntimacyRequest Once() => new(Panel.Revision, IntimacyCommand.Start, Contact, once: true);
        bool Active() => IntimacyTest.Descendants(Ui.WindowRoot.Children.Single(c => c.Name == "PrivateInteraction"))
            .Any(c => c.Name == "DecisionStop");

        await PartnerSends(Once());
        await Pair.Client.WaitAssertion(() =>
        {
            Assert.That(Active(), Is.True);
            Assert.That(Find<LineEdit>("ActionSearch").VisibleInTree, Is.True, "The list of actions stays open.");
            Assert.That(Find<ProgressBar>("TimeLeft").Visible, Is.False, "There is no long countdown.");
        });
        await Pair.RunTicksSync(Second * 2);
        await Pair.Client.WaitAssertion(() =>
        {
            var cues = Effects().Cues.Select(c => c.Cue).ToArray();
            Assert.That(cues.Where(c => c.Effect == InteractionEffect.Start), Is.Not.Empty);
            Assert.That(cues.Where(c => c.Effect == InteractionEffect.Stop), Is.Not.Empty);
            Assert.That(cues.Where(c => c.Effect != InteractionEffect.Start).All(c => c.Quiet), Is.True, "Only its start is heard.");
        });
        byte built = 0;
        await Pair.Client.WaitAssertion(() => Assert.That(Active(), Is.False, "It ended by itself."));
        await Pair.Server.WaitAssertion(() =>
        {
            built = Sessions.Pleasure(Source)!.Value;
            Assert.That(built, Is.GreaterThan(0));
        });
        await Pair.RunTicksSync(Second * 4);
        await Pair.Server.WaitAssertion(() => Assert.That(Sessions.Pleasure(Source)!.Value, Is.EqualTo(built), "It fades later."));
        await Pair.RunTicksSync(Second * 8);
        await Pair.Server.WaitAssertion(() => Assert.That(Sessions.Pleasure(Source)!.Value, Is.LessThan(built)));

        // Repeated by default, until the player clears the box in the panel.
        await PartnerSends(IntimacyCommand.Start, Contact);
        await Pair.RunTicksSync(Second * 4);
        try
        {
            await Pair.Client.WaitAssertion(() =>
            {
                Assert.That(Active(), Is.True, "It goes on.");
                Assert.That(Find<CheckBox>("Repeat").Pressed, Is.True);
                WGButtonTestInput.Click(Find<CheckBox>("Repeat"));
            });
            await Pair.RunTicksSync(Second * 3);
            await Pair.Client.WaitAssertion(() =>
            {
                Assert.That(Active(), Is.False, "Either player can end the repeating.");
                Assert.That(Pair.Client.CfgMan.GetCVar(InteractionPreferences.Repeat), Is.False);
            });
        }
        finally
        {
            await Pair.Client.WaitPost(() => Pair.Client.CfgMan.SetCVar(InteractionPreferences.Repeat, true));
        }

        await Pair.Server.WaitPost(() => Sessions.Pleasure(Source)!.Adjust(10000));
        await PartnerSends(Once());
        await Pair.RunTicksSync(Second * 4);
        await Pair.Client.WaitAssertion(() => Assert.That(Active(), Is.True, "The climax countdown is still running."));
        await PartnerSends(IntimacyCommand.Settle);
    });

    [Test]
    public Task LiveRhythmChange() => Run(new SceneSetup(), async () =>
    {
        await Start();
        await PartnerSends(new IntimacyRequest(Panel.Revision, IntimacyCommand.Tune,
            pace: InteractionPace.Quick, intensity: InteractionIntensity.Strong));
        await Pair.RunTicksSync(3);
        await Pair.Client.WaitAssertion(() =>
        {
            Assert.That(Find<Button>("PaceQuick").Pressed, Is.True);
            Assert.That(Find<Button>("IntensityStrong").Pressed, Is.True);
            var description = Find<RichTextLabel>("ActionDescription");
            Assert.That(description.GetMessage(), Does.Contain("[bold]"));
            Assert.That(description.Modulate, Is.EqualTo(Strong));
        });
        await PlayerSends(IntimacyCommand.Discreet);
        await PlayerSends(IntimacyCommand.Discreet);
        await Pair.RunTicksSync(68);
        await Pair.Client.WaitAssertion(() => Assert.That(LinesWith(Loc.GetString("wg-intimacy-manner-Body-Quick-Strong")),
            Is.EqualTo(1), "A settled rhythm is described once."));
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(ArousalOf(Target), Is.GreaterThanOrEqualTo(7));
            Assert.That(ArousalOf(Source), Is.EqualTo(100));
        });
        await Finish();
        await PlayerSends(IntimacyCommand.AttachedTouch);
        await Pair.RunTicksSync(3);
        await Pair.Client.WaitAssertion(() =>
            Assert.That(Find<Button>("ControlAttachedRest").VisibleInTree, Is.True));
        await PartnerSends(IntimacyCommand.AttachedRest);
        await PlayerSends(IntimacyCommand.Stop);
        await CheckDeposit();
    });

    /// <summary>
    /// Report 2943: whoever changes the rhythm is named to the other, and the one leading can switch a partner's
    /// controls off. Here the real client leads and the dummy partner is the one tuning.
    /// </summary>
    [Test]
    public Task PartnerRhythmIsNamedAndCanBeKept() => Run(new SceneSetup(), async () =>
    {
        IntimacyRequest Tune(InteractionPace pace, InteractionIntensity intensity) =>
            new(Panel.Revision, IntimacyCommand.Tune, pace: pace, intensity: intensity);

        await PlayerSends(IntimacyCommand.Start, "WGManualShaft");
        await PartnerSends(Tune(InteractionPace.Quick, InteractionIntensity.Strong));

        var line = string.Empty;
        await Pair.Server.WaitPost(() => line = Loc.GetString("wg-intimacy-tuned-by", ("name", Identity.Name(Source, Em, Target)),
            ("pace", Loc.GetString("wg-intimacy-pace-Quick")),
            ("strength", Loc.GetString("wg-intimacy-intensity-Strong"))));
        await ClientWaitFor(() => LinesWith(line) == 1, "The leader wasn't told once who changed the rhythm.");

        try
        {
            // The panel is sent anew once the setting has reached the server and the session has taken it up.
            var revision = Panel.Revision;
            await Pair.Client.WaitPost(() => Pair.Client.CfgMan.SetCVar(InteractionPreferences.PartnerTune, false));
            await ClientWaitFor(() => Panel.Revision > revision, "The setting never reached the session.");
            await Rejects(Tune(InteractionPace.Slow, InteractionIntensity.Gentle), "A partner changed a kept rhythm.");
            await Pair.Client.WaitAssertion(() =>
            {
                Assert.That(Find<Button>("PaceQuick").Pressed, Is.True, "The rhythm stays as it was.");
                Assert.That(Find<Button>("PaceSlow").Disabled, Is.False, "The one leading keeps their own controls.");
            });

            await PlayerSends(Tune(InteractionPace.Slow, InteractionIntensity.Gentle));
            await ClientWaitFor(() => Find<Button>("PaceSlow").Pressed, "The one leading can still change the rhythm.");
        }
        finally
        {
            await Pair.Client.WaitPost(() => Pair.Client.CfgMan.SetCVar(InteractionPreferences.PartnerTune, true));
        }
    });

    /// <summary>Someone who only pleases another gets aroused by it, and no more than that.</summary>
    [Test]
    public Task OnlyTheirOwnPleasureCounts() => Run(new SceneSetup { ClimaxSeconds = 1 }, async () =>
    {
        await Pair.Server.WaitAssertion(() =>
        {
            int Limit(string id, bool lead) => Pair.Server.ProtoMan.Index<IntimacyActionPrototype>(id).PleasureLimit(lead);
            Assert.Multiple(() =>
            {
                foreach (var id in new[] { "WGTailBrush", "WGTailStroke", "WGTailGroom", "WGNeckKiss", "WGFootRub" })
                    Assert.That((Limit(id, true), Limit(id, false)), Is.EqualTo((0, 0)), id);
                foreach (var id in new[] { "WGManualShaft", "WGOralVulva", "WGFootShaft", "WGVaginalFinger", "WGGraspGroin" })
                    Assert.That((Limit(id, true), Limit(id, false)), Is.EqualTo((0, 100)), id);
                foreach (var id in new[] { "WGNippleTouch", "WGPaddlePat", "WGFangsThigh" })
                    Assert.That(Limit(id, false), Is.EqualTo(IntimacyActionPrototype.TeasePleasure), id);
                foreach (var id in new[] { "WGVaginalContact", "WGGrind", "WGOvipositorVaginal", "WGMawSuck" })
                    Assert.That((Limit(id, true), Limit(id, false)), Is.EqualTo((100, 100)), id);
                Assert.That((Limit("WGOralPenetration", true), Limit("WGOralPenetration", false)), Is.EqualTo((100, 0)));
            });
            Assert.That(Arousal.SetArousal((Target, Em.GetComponent<GenitalsComponent>(Target)), 0), Is.True);
        });
        await PlayerSends(IntimacyCommand.Start, "WGManualShaft");
        await WaitFor(() => Sessions.Pleasure(Source)!.Value > 0, "pleasure from a hand");
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(ArousalOf(Target), Is.GreaterThan(0));
            Assert.That(Sessions.Pleasure(Target)!.Value, Is.Zero);
            Sessions.Pleasure(Target)!.Adjust(10000);
        });
        await Pair.RunTicksSync(Second * 3);
        await Pair.Server.WaitAssertion(() =>
            Assert.That(Sessions.Pleasure(Target)!.Value, Is.EqualTo(100), "Nothing touches them, so they don't come."));
    });

    [Test]
    public Task RolesGainAndSpendDifferently() => Run(new SceneSetup(), async () =>
    {
        await PartnerSends(IntimacyCommand.Discreet);
        await Pair.Server.WaitAssertion(() =>
            Assert.That(Arousal.SetArousal((Source, Em.GetComponent<GenitalsComponent>(Source)), 0), Is.True));
        await PartnerSends(IntimacyCommand.Start, Contact);
        await WaitFor(() => ArousalOf(Source) > 0, "first paired action tick");
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(ArousalOf(Source), Is.EqualTo(5));
            Assert.That(ArousalOf(Target), Is.EqualTo(6));
            Assert.That(Sessions.Pleasure(Source)!.Value, Is.EqualTo(2));
            Assert.That(Sessions.Pleasure(Target)!.Value, Is.EqualTo(3));
            var stamina = Em.System<StaminaSystem>();
            Assert.That(stamina.GetStaminaDamage(Source), Is.GreaterThan(stamina.GetStaminaDamage(Target)));
            Sessions.Pleasure(Source)!.Adjust(10000);
            Assert.That(Arousal.SetArousal((Source, Em.GetComponent<GenitalsComponent>(Source)), 100), Is.True);
        });
        await Pair.Client.WaitAssertion(() => Assert.That(Effects().Cues, Is.Empty,
            "Discreet mode suppresses cues on the receiving client."));
        await Finish(drips: false);
        await PlayerSends(IntimacyCommand.Stop);
        await CheckDeposit();
    });

    [Test]
    public Task PausesPosesAndCatalogue() => Run(new SceneSetup
    {
        Positions = true, Continuity = true, Pairing = true, Reactions = true,
        Prepare = (_, player) => player.SourceProfile = player.SourceProfile!.WithPhysiology(new InteractionPhysiology
            { Reactions = new ReactionOptions { PauseAt = 3, Emotes = true } }),
    }, async () =>
    {
        await Start();
        var active = Panel.Revision;
        await WaitFor(() => Panel.Revision > active, "threshold pause");
        await Pair.RunTicksSync(3);
        await Pair.Client.WaitAssertion(() => Assert.That(Find<Button>("ControlResume").VisibleInTree, Is.True));
        await PartnerSends(IntimacyCommand.Pause);
        await PlayerSends(IntimacyCommand.Resume);
        await Pair.RunTicksSync(95);
        await Pair.Server.WaitAssertion(() => Assert.That(ArousalOf(Target), Is.EqualTo(6)));
        await PartnerSends(IntimacyCommand.Resume);
        await Rejects(new IntimacyRequest(Panel.Revision, IntimacyCommand.Arrange, stance: PairPose.Lap),
            "A lap needs a seated partner.");
        await PartnerSends(new IntimacyRequest(Panel.Revision, IntimacyCommand.Arrange, stance: PairPose.Facing, embrace: true));
        await Pair.RunTicksSync(5);
        await Pair.Client.WaitAssertion(() =>
        {
            Assert.That(Find<Button>("ReleasePosition").VisibleInTree, Is.True);
            WGButtonTestInput.Click(Find<ContainerButton>("MoreActions"));
            Assert.That(Find<Button>("DecisionStop").VisibleInTree, Is.True);
        });
        await Pair.RunTicksSync(3);
        await Pair.Client.WaitAssertion(() =>
        {
            Assert.That(Find<ContainerButton>("TabFavorites").VisibleInTree, Is.True);
            Assert.That(Find<ContainerButton>("TabBoundaries").VisibleInTree, Is.False);
            Assert.That(Find<Button>("ControlPause").GlobalPosition.Y,
                Is.EqualTo(Find<Button>("DecisionStop").GlobalPosition.Y).Within(2));
        });
        // A partner's changes must not close the catalogue or refill the clock.
        var time = Find<ProgressBar>("TimeLeft").Value;
        await PartnerSends(IntimacyCommand.ShareNearby);
        await PartnerSends(IntimacyCommand.UnshareNearby);
        await Pair.RunTicksSync(3);
        await Pair.Client.WaitAssertion(() =>
        {
            Assert.That(Find<ContainerButton>("TabFavorites").VisibleInTree, Is.True);
            Assert.That(Find<ProgressBar>("TimeLeft").Value, Is.LessThanOrEqualTo(time));
            WGButtonTestInput.Click(Find<ContainerButton>("MoreActions"));
        });
        await Pair.RunTicksSync(3);
        await Pair.Client.WaitAssertion(() =>
        {
            Assert.That(Find<ContainerButton>("TabFavorites").VisibleInTree, Is.False);
            Assert.That(Find<Button>("ControlPause").VisibleInTree, Is.True);
        });
        await PartnerSends(IntimacyCommand.Start, "WGSettle");
        await Pair.RunTicksSync(4);
        await Pair.Client.WaitAssertion(() => Assert.That(Find<Button>("DecisionStop").VisibleInTree, Is.True));
        await Pair.RunTicksSync(165);
        await PartnerSends(IntimacyCommand.Start, Contact);
        await Finish();
        await PlayerSends(IntimacyCommand.Stop);
        await CheckDeposit();
    });

    /// <summary>Sprite order follows either player's choice, with an attachment that times out or without one.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public Task PoseAndSpriteOrderOutlastTheFinish(bool attached) => Run(new SceneSetup
    {
        Positions = true, Pairing = true, KnotSeconds = attached ? 1 : 30, CanBeKnotted = attached,
    }, async () =>
    {
        await Start();
        await PartnerSends(new IntimacyRequest(Panel.Revision, IntimacyCommand.Arrange, stance: PairPose.Facing, embrace: true));
        var before = 0;
        await Pair.Client.WaitPost(() => before = SceneLines());
        await Finish(attaches: attached);

        var client = Pair.Client.EntMan;
        var first = client.GetEntity(Em.GetNetEntity(Source));
        var second = client.GetEntity(Em.GetNetEntity(Target));
        int Depth(EntityUid entity) => client.GetComponent<SpriteComponent>(entity).DrawDepth;
        async Task Layer(InteractionLayer layer)
        {
            await PartnerSends(new IntimacyRequest(Panel.Revision, IntimacyCommand.SetLayer, layer: layer));
            await Pair.RunTicksSync(3);
        }

        if (!attached)
            await PlayerSends(IntimacyCommand.Settle);
        var initial = 0;
        await Pair.RunTicksSync(3);
        await Pair.Client.WaitAssertion(() =>
        {
            Assert.That(Find<Button>("ReleasePosition").VisibleInTree, Is.True);
            initial = Depth(first);
        });
        await Layer(InteractionLayer.Self);
        await Pair.Client.WaitAssertion(() => Assert.That(Depth(first), Is.GreaterThan(Depth(second))));
        await Layer(InteractionLayer.Partner);
        await Pair.Client.WaitAssertion(() => Assert.That(Depth(second), Is.GreaterThan(Depth(first))));
        await Layer(InteractionLayer.Automatic);
        if (attached)
            await WaitFor(() => !Joined(), "timed release");
        await Pair.RunTicksSync(4);
        await Pair.Client.WaitAssertion(() =>
        {
            Assert.That(Depth(first), Is.EqualTo(initial));
            Assert.That(SceneLines() - before, Is.EqualTo(attached ? 1 : 0),
                "One line on attachment, none without it or for later layer changes.");
            WGButtonTestInput.Click(Find<Button>("ReleasePosition"));
        });
        await Pair.RunTicksSync(8);
        await Pair.Client.WaitAssertion(() => Assert.That(Find<Button>("ReleasePosition").VisibleInTree, Is.False));
        await CheckDeposit();
    });

    /// <summary>Whoever's mouth is used loses air, whichever side leads, up to the cap and without ending the session.</summary>
    [TestCase("WGOralPenetration", false)]
    [TestCase("WGReceiveOral", true)]
    public Task ChokingCostsAir(string action, bool playerLeads) => Run(new SceneSetup(), async () =>
    {
        ProtoId<DamageTypePrototype> airloss = "Asphyxiation";
        // Both bodies share the same air, so the partner's own airloss is the baseline.
        float Choked() => Airloss(Target) - Airloss(Source);
        float Airloss(EntityUid body) =>
            Em.GetComponent<DamageableComponent>(body).Damage.DamageDict.GetValueOrDefault(airloss).Float();

        if (playerLeads)
            await PlayerSends(IntimacyCommand.Start, action);
        else
            await PartnerSends(IntimacyCommand.Start, action);
        await Pair.RunTicksSync(Second * 5);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Choked(), Is.GreaterThan(2f));
            var type = Pair.Server.ResolveDependency<IPrototypeManager>().Index(airloss);
            foreach (var body in new[] { Source, Target })
            {
                Em.System<DamageableSystem>().TryChangeDamage(body,
                    new DamageSpecifier(type, 60 - Airloss(body)), ignoreResistances: true);
            }
        });
        await Pair.RunTicksSync(Second * 4);
        await Pair.Server.WaitAssertion(() => Assert.That(Choked(), Is.EqualTo(0f).Within(1.1f), "Choking stops at the cap."));
        Assert.That(Panel.IsOpen, Is.True, "Choking is not a hit.");
    });

    [Test]
    public Task HitEndsTheSession() => Run(new SceneSetup(), async () =>
    {
        await Start();
        await Finish();
        await Pair.Server.WaitPost(() =>
        {
            ProtoId<DamageTypePrototype> blunt = "Blunt";
            var type = Pair.Server.ResolveDependency<IPrototypeManager>().Index(blunt);
            Em.System<DamageableSystem>().TryChangeDamage(Target, new DamageSpecifier(type, 1), origin: Source);
        });
        await WaitFor(() => !Panel.IsOpen && !Joined(), "incoming hit");
    });

    [Test]
    public Task CombatEndsTheSession() => Run(new SceneSetup
    {
        Positions = true, Physiology = true,
        Prepare = (partner, player) =>
        {
            partner.SourceProfile = partner.SourceProfile!.WithPhysiology(new InteractionPhysiology
                { KnotSeconds = 12, Capacity = 3, ProductionPerMinute = 60 });
            player.SourceProfile = player.SourceProfile!.WithPhysiology(new InteractionPhysiology { KnotSeconds = 7 });
            Assert.That(Sessions.KnotDuration(Source, Target), Is.EqualTo(7));
        },
    }, async () =>
    {
        await Start();
        await Finish();
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Em.GetComponent<PrivateFluidComponent>(Target).Internal.Volume.Int(), Is.EqualTo(3));
            Assert.That(Fluids.CanDeposit(Source, Target), Is.False);
            Em.System<SharedCombatModeSystem>().SetInCombatMode(Target, true);
        });
        await WaitFor(() => !Panel.IsOpen && !Joined(), "combat release");
        await Pair.RunTicksSync(65);
        await Pair.Server.WaitAssertion(() => Assert.That(Fluids.CanDeposit(Source, Target), Is.True));
    });

    [Test]
    public Task WithdrawnConsentClearsEverything() => Run(new SceneSetup(), async () =>
    {
        await Start();
        await Finish();
        await GenitalConsentTestHelpers.SetPlayerConsent(Pair, MasterToggle);
        await WaitFor(() => !Panel.IsOpen && !Em.HasComponent<PrivateFluidComponent>(Target),
            "consent withdrawal to clear the session and deposits");
        await CheckNothingLeft();
    });

    [Test]
    public Task MasterSwitchClearsEverything() => Run(new SceneSetup(), async () =>
    {
        await Start();
        await Finish();
        await Pair.Server.WaitPost(() => Cfg.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, false));
        await CheckNothingLeft();
    });

    [Test]
    public Task OutdatedStopStillWorks() => Run(new SceneSetup(), async () =>
    {
        await PartnerSends(IntimacyCommand.Start, Contact);
        var active = Panel.Revision;
        await PartnerSends(IntimacyCommand.Discreet);
        await PlayerSends(new IntimacyRequest(active, IntimacyCommand.Stop));
        await Pair.RunTicksSync(Second * 3);
        await Rejects(new IntimacyRequest(Panel.Revision, IntimacyCommand.Start, Contact),
            "The stopped partner cannot immediately restart.");
        await CheckNothingLeft();
        await Pair.Server.WaitAssertion(() => Assert.That(ArousalOf(Target), Is.Zero));
    });
}
