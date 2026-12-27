using System.Linq;
using Content.Client._WG.DisplayOptions;
using Content.Client._WG.WolfChem.Narcotics;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Client.UserInterface.Systems.Chat;
using Content.Server._WG.Intimacy;
using Content.Server._WG.WolfChem.Neuroware;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Systems;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Profile;
using Content.Shared._WG.Intimacy;
using Content.Shared._WG.WolfChem.Narcotics;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Humanoid;
using Content.Shared.Verbs;
using Content.Shared.Alert;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Localization;
using static Content.IntegrationTests.Tests._WG.Genitals.GenitalTestHelpers;

namespace Content.IntegrationTests.Tests._WG.Intimacy;

/// <summary>Exercise the shaker, normal metabolism, the consent gate and its revocation on a connected character.</summary>
[TestFixture]
public sealed class AphrodisiacTest
{
    [TestCase("JuiceBerry", "JuiceCherry", "WGRoseglow")]
    [TestCase("JuicePineapple", "JuiceApple", "WGSunbright")]
    public async Task ShakerRecipe(string baseJuice, string secondJuice, string product)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var solutions = em.System<SharedSolutionContainerSystem>();
        await server.WaitAssertion(() =>
        {
            var shaker = em.SpawnAttachedTo("DrinkShaker", map.GridCoords);
            try
            {
                var mixer = em.GetComponent<ReactionMixerComponent>(shaker);
                Assert.That(solutions.TryGetSolution(shaker, "drink", out var batch, out var drink), Is.True);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyEnabled, true);
                solutions.TryAddReagent(batch!.Value, baseJuice, 10);
                solutions.TryAddReagent(batch.Value, secondJuice, 5);
                solutions.TryAddReagent(batch.Value, "SodaWater", 5);
                solutions.UpdateChemicals(batch.Value, mixerComponent: mixer);
                Assert.That(drink!.GetTotalPrototypeQuantity(product).Int(), Is.Zero);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, false);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyAphrodisiacsEnabled, true);
                solutions.UpdateChemicals(batch.Value, mixerComponent: mixer);
                Assert.That(drink.GetTotalPrototypeQuantity(baseJuice).Int(), Is.EqualTo(10));
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, true);
                solutions.UpdateChemicals(batch.Value, mixerComponent: mixer);
                Assert.That(drink.GetTotalPrototypeQuantity(product).Int(), Is.EqualTo(20));
            }
            finally
            {
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, true);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyAphrodisiacsEnabled, false);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyEnabled, false);
                em.DeleteEntity(shaker);
            }
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("gate")]
    [TestCase("rose")]
    [TestCase("sun")]
    [TestCase("tablet")]
    [TestCase("cartridge")]
    [TestCase("purge")]
    [TestCase("fade")]
    [TestCase("withdraw")]
    [TestCase("disable")]
    public async Task DoseInBody(string ending)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var system = em.System<InteractionDrinkSystem>();
        var loc = server.ResolveDependency<ILocalizationManager>();
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var uid = player.Body;
        var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
        int Lines(string key) => ui.GetUIController<ChatUIController>().History
            .Count(entry => entry.Msg.WrappedMessage.Contains(loc.GetString(key)));
        bool Alert(string id) => em.System<AlertsSystem>().IsShowingAlert(uid, id);
        void Inject(string reagent, float units) => Assert.That(em.System<BloodstreamSystem>()
            .TryAddToChemicals(uid, new Solution(reagent, units)), Is.True);

        try
        {
            await Exercise();
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyAphrodisiacsEnabled, false);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyEnabled, false);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyPhysiology, false);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, true);
            });
        }
        await pair.CleanReturnAsync();

        async Task Exercise()
        {
            // Pooled clients keep their chat history between tests.
            var ended = 0;
            await pair.Client.WaitPost(() => ended = Lines("wg-intimacy-dose-end"));
            await server.WaitPost(() =>
            {
                em.System<AtmosphereSystem>().SetMapAtmosphere(player.Map.MapUid, false, WolfmedScenario.Air());
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyEnabled, true);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyAphrodisiacsEnabled, true);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyPhysiology, true);
            });
            await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, "WGIntimacy");
            await server.WaitPost(() =>
            {
                SetMirror(em, uid, penis: new GenitalOrganState { Shape = PenisHuman, Step = 1, LengthCm = 15 });
                Inject("WGSunbright", 5);
                Inject("WGRoseglow", 5);
            });
            await pair.RunTicksSync(server.Timing.TickRate * 7);
            await server.WaitAssertion(() =>
            {
                Assert.That(system.Sensitivity(uid), Is.EqualTo(100), "The drug does nothing without the player's opt-in.");
                Assert.That(em.GetComponent<GenitalsComponent>(uid).Arousal, Is.Zero);
                Assert.That(Alert("WGRoseglow") || Alert("WGSunbright"), Is.False);
            });
            await pair.Client.WaitAssertion(() => Assert.That(Lines("wg-intimacy-dose-start-both"), Is.Zero));
            var started = 0;
            await pair.Client.WaitPost(() => started = Lines("wg-intimacy-dose-start-Roseglow"));
            if (ending == "gate")
            {
                await server.WaitPost(() => em.GetComponent<HumanoidAppearanceComponent>(uid).Age = 17);
                await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, "WGIntimacy", "WGAphrodisiacs");
                await pair.RunTicksSync(server.Timing.TickRate * 3);
                await server.WaitAssertion(() =>
                {
                    Assert.That(system.Sensitivity(uid), Is.EqualTo(100), "Adult characters only.");
                    Assert.That(Alert("WGSunbright"), Is.False);
                });
                return;
            }

            await server.WaitPost(() => em.System<BloodstreamSystem>().FlushChemicals(uid, "", 100));
            await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, "WGIntimacy", "WGAphrodisiacs");
            if (ending == "rose")
            {
                await server.WaitPost(() => Inject("WGRoseglow", 3));
                await pair.RunTicksSync(server.Timing.TickRate * 9);
                await server.WaitAssertion(() =>
                {
                    Assert.That(em.GetComponent<GenitalsComponent>(uid).Arousal, Is.EqualTo(4));
                    Assert.That(Alert("WGRoseglow"), Is.True);
                    Assert.That(Alert("WGSunbright"), Is.False);
                });
                await pair.Client.WaitAssertion(() =>
                {
                    Assert.That(Lines("wg-intimacy-dose-start-Roseglow") - started, Is.EqualTo(1));
                    pair.Client.EntMan.System<Content.Client._WG.Intimacy.AphrodisiacSystem>().FrameUpdate(1f);
                    var rose = pair.Client.EntMan.System<WGWorldEffectsSystem>().Sample();
                    Assert.That(rose.Midtones.X, Is.GreaterThan(rose.Midtones.Y));
                    Assert.That(rose.Edge.Z, Is.Positive);
                    Assert.That(rose.Highlights.X, Is.Zero);
                });
                await pair.RunTicksSync(server.Timing.TickRate * 20);
                await pair.Client.WaitAssertion(() => Assert.That(Enumerable.Range(1, 3)
                    .Sum(i => Lines($"wg-intimacy-dose-Roseglow-0-{i}")), Is.Positive, "Status lines keep coming."));
                return;
            }
            if (ending is "tablet" or "cartridge")
            {
                await server.WaitAssertion(() =>
                {
                    var cartridge = ending == "cartridge";
                    if (cartridge)
                        em.EnsureComponent<WGNeurowarePortComponent>(uid);
                    var item = em.SpawnAttachedTo(cartridge ? "WGSunbrightProgram" : "WGSunbrightTablet", player.Map.GridCoords);
                    Assert.That(em.System<SharedHandsSystem>().TryPickupAnyHand(uid, item), Is.True);
                    em.EventBus.RaiseLocalEvent(item, new UseInHandEvent(uid));
                    Assert.That(system.Sensitivity(uid), Is.EqualTo(cartridge ? 200 : 100));
                    if (cartridge)
                        Assert.That(em.IsQueuedForDeletion(item), Is.True);
                });
                // Allow the standard stomach digestion delay before checking the tablet.
                await pair.RunTicksSync(server.Timing.TickRate * (ending == "tablet" ? 25 : 5));
                await server.WaitAssertion(() =>
                {
                    Assert.That(Alert("WGSunbright"), Is.True);
                    Assert.That(system.Sensitivity(uid), Is.EqualTo(ending == "cartridge" ? 175 : 150));
                });
                return;
            }

            await server.WaitPost(() => Inject("WGSunbright", ending == "fade" ? 1.08f : 3.5f));
            await GenitalConsentTestHelpers.WaitFor(pair, () => Alert("WGSunbright"), "dose in the blood");
            await server.WaitAssertion(() =>
            {
                Assert.That(system.Sensitivity(uid), Is.EqualTo(150));
                var body = em.GetComponent<GenitalsComponent>(uid);
                body.SourceProfile = GenitalProfile.Empty.WithPhysiology(new InteractionPhysiology { Sensitivity = 180 });
                Assert.That(system.Sensitivity(uid), Is.EqualTo(200));
                body.SourceProfile = GenitalProfile.Empty.WithPhysiology(new InteractionPhysiology { Sensitivity = 0 });
                Assert.That(system.Sensitivity(uid), Is.Zero);
                body.SourceProfile = GenitalProfile.Empty;
            });
            if (ending == "sun")
            {
                var sessions = em.System<IntimacySystem>();
                var panel = pair.Client.EntMan.System<Content.Client._WG.Intimacy.IntimacySystem>();
                await server.WaitPost(() =>
                {
                    var verbs = em.System<SharedVerbSystem>();
                    var text = server.ResolveDependency<ILocalizationManager>().GetString("wg-intimacy-self");
                    verbs.ExecuteVerb(verbs.GetLocalVerbs(uid, uid, typeof(InteractionVerb))
                        .Single(v => v.Text == text), uid, uid);
                });
                await GenitalConsentTestHelpers.WaitFor(pair, () => panel.IsOpen, "private panel");
                await server.WaitPost(() => sessions.Handle(player.Session, new IntimacyRequest(panel.Revision,
                    IntimacyCommand.Start, "WGManualShaft", intensity: InteractionIntensity.Strong)));
                await pair.RunTicksSync(server.Timing.TickRate / 2);
                await GenitalConsentTestHelpers.WaitFor(pair,
                    () => em.GetComponent<GenitalsComponent>(uid).Arousal > 0, "Sunbright contact");
                await server.WaitAssertion(() =>
                {
                    Assert.That(em.GetComponent<GenitalsComponent>(uid).Arousal, Is.EqualTo(6));
                    Assert.That(sessions.Pleasure(uid)!.Value, Is.EqualTo(4));
                    sessions.Pleasure(uid)!.Adjust(9300);
                    var drugs = em.EnsureComponent<WGIntoxicationComponent>(uid);
                    drugs.Levels["WGChorus"] = drugs.Fed["WGChorus"] = 7f;
                    drugs.Levels["WGOpium"] = drugs.Fed["WGOpium"] = 3f;
                    drugs.Levels["WGBarAlcohol"] = drugs.Fed["WGBarAlcohol"] = 3f;
                    em.Dirty(uid, drugs);
                });
                await pair.RunTicksSync(server.Timing.TickRate * 2);
                await pair.Client.WaitAssertion(() =>
                {
                    var client = pair.Client;
                    var world = client.EntMan.System<WGWorldEffectsSystem>();
                    var drugs = client.ResolveDependency<IOverlayManager>().GetOverlay<WGIntoxicationOverlay>();
                    client.EntMan.System<WGIntoxicationSystem>().FrameUpdate(1f);
                    panel.FrameUpdate(1f);
                    var mix = world.Sample();
                    Assert.That(drugs.Intensity(WGDrugFamily.Psychedelic), Is.Positive);
                    Assert.That(drugs.Intensity(WGDrugFamily.Alcohol), Is.Positive);
                    Assert.That(drugs.Intensity(WGDrugFamily.Opioid), Is.Positive);
                    Assert.That(drugs.Intensity(WGDrugFamily.Empathogen), Is.Zero);
                    foreach (var family in System.Enum.GetValues<WGDrugFamily>())
                        Assert.That(() => drugs.Intensity(family), Throws.Nothing, $"{family} has no overlay channel.");
                    Assert.That(drugs.Persistence, Is.InRange(0.1f, 0.93f));
                    Assert.That(mix.Focus, Is.InRange(0.9f, 1f));
                    Assert.That(mix.Highlights.X, Is.GreaterThan(mix.Highlights.Z));
                    Assert.That(mix.Edge.X, Is.Positive);
                    try
                    {
                        client.CfgMan.SetCVar(InteractionPreferences.ScreenEffects, false);
                        var publicOnly = world.Sample();
                        Assert.That(publicOnly.Highlights.X, Is.Zero);
                        Assert.That(publicOnly.Edge.X, Is.Zero);
                        Assert.That(publicOnly.Focus, Is.InRange(0.01f, 0.5f));
                        client.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.ReducedMotion, true);
                        Assert.That(drugs.Persistence, Is.Zero);
                    }
                    finally
                    {
                        client.CfgMan.SetCVar(InteractionPreferences.ScreenEffects, true);
                        client.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.ReducedMotion, false);
                    }
                });
            }
            if (ending == "purge")
            {
                await server.WaitPost(() => em.System<BloodstreamSystem>().FlushChemicals(uid, "", 100));
                await pair.RunTicksSync(server.Timing.TickRate);
                await server.WaitAssertion(() =>
                {
                    Assert.That(Alert("WGSunbright"), Is.False);
                    Assert.That(system.Sensitivity(uid), Is.EqualTo(100));
                });
                return;
            }
            if (ending == "withdraw")
                await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, "WGIntimacy");
            else if (ending == "disable")
                await server.WaitPost(() => server.CfgMan.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, false));
            else if (ending == "fade")
                await pair.RunTicksSync(server.Timing.TickRate * 14);
            else
                return;

            await GenitalConsentTestHelpers.WaitFor(pair, () => !Alert("WGSunbright"), "end of the dose");
            await pair.RunTicksSync(5);
            await pair.Client.WaitAssertion(() =>
            {
                pair.Client.EntMan.System<Content.Client._WG.Intimacy.AphrodisiacSystem>().FrameUpdate(2f);
                Assert.That(pair.Client.EntMan.System<WGWorldEffectsSystem>().Sample().Highlights.X, Is.Zero);
                Assert.That(Lines("wg-intimacy-dose-end") - ended, Is.EqualTo(ending == "fade" ? 1 : 0));
            });
            await server.WaitAssertion(() => Assert.That(system.Sensitivity(uid), Is.EqualTo(100)));
        }
    }
}
