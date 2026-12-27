using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Client._Common.Consent.UI;
using Content.Client._WG.Genitals;
using Content.Client._WG.Genitals.UI;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Options.UI;
using Content.Client.UserInterface.Systems.EscapeMenu;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._WG.Intimacy;
using Content.Server.Nutrition.Components;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Profile;
using Content.Shared._WG.Intimacy;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Components;
using Content.Shared.Nutrition.Components;
using Nett;
using Robust.Client.GameObjects;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;
using static Content.IntegrationTests.Tests._WG.Genitals.GenitalTestHelpers;

namespace Content.IntegrationTests.Tests._WG.Intimacy;

/// <summary>Live creator controls, owner-only stage display, shared overlays and effects cleanup.</summary>
[TestFixture]
public sealed class PregnancyTest
{
    private static IEnumerable<Control> Children(Control parent) =>
        parent.Children.SelectMany(child => new[] { child }.Concat(Children(child)));

    [Test]
    public async Task CreatorTab()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var client = pair.Client;
        var states = client.ResolveDependency<IStateManager>();
        await pair.RunTicksSync(1);
        await PoolManager.WaitUntil(client, () => states.CurrentState is LobbyState, 600);
        // PoolManager disables the development preset. Exercise its actual values without loading unrelated settings.
        var flags = new[]
        {
            WolfgateCVars.IntimacyEnabled, WolfgateCVars.IntimacyPositions, WolfgateCVars.IntimacyPhysiology,
            WolfgateCVars.IntimacyClimaxEnabled, WolfgateCVars.IntimacyReproductionEnabled, WolfgateCVars.IntimacyKnottingEnabled,
            WolfgateCVars.IntimacyOvipositionEnabled, WolfgateCVars.IntimacyFluids, WolfgateCVars.IntimacyAphrodisiacsEnabled,
            WolfgateCVars.IntimacyEquipment, WolfgateCVars.IntimacyLeaks,
            WolfgateCVars.IntimacyReactions, WolfgateCVars.IntimacySpecies, WolfgateCVars.IntimacyPairing,
            WolfgateCVars.IntimacyContinuity,
        };
        await server.WaitAssertion(() =>
        {
            using var file = server.ResolveDependency<IResourceManager>().ContentFileRead("/ConfigPresets/Build/development.toml");
            var wg = (TomlTable) Toml.ReadStream(file)["wg"];
            foreach (var flag in flags)
            {
                var value = wg[flag.Name["wg.".Length..]].Get<bool>();
                Assert.That(value, Is.True, flag.Name);
                server.CfgMan.SetCVar(flag, value);
            }
        });
        await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle);
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        await client.WaitPost(() => ui.GetUIController<OptionsUIController>().OpenWindow(OptionsMenu.ConsentTabIndex));
        await pair.RunTicksSync(3);
        await client.WaitAssertion(() =>
        {
            var options = ui.WindowRoot.Children.OfType<OptionsMenu>().Single();
            var toggles = Children(options).OfType<ConsentToggleControl>().ToDictionary(t => t.ConsentToggleProtoId.Id);
            foreach (var id in new[] { "WGIntimacy", "WGIntimacyNearby", "WGIntimacyFluids", "WGAphrodisiacs", "WGReproduction",
                         "WGSharePregnancy", "WGPregnancySymptoms", "WGIntimacyVoice", "WGIntimacyGear", "WGIntimacyLeaks" })
            {
                Assert.That(toggles[id].VisibleInTree, Is.True, id);
                Assert.That(toggles[id].State, Is.EqualTo("off"), id);
            }
            Assert.That(toggles["WGIntimacy"].ConsentToggleOnButton.Disabled, Is.False);
            Assert.That(toggles["WGAphrodisiacs"].ConsentToggleOnButton.Disabled, Is.True);
            // The pooled client reuses this window across tests.
            options.WgShowStockTab(0);
            options.Close();
        });
        HumanoidProfileEditor profile = default!;
        WolfgateGenitalEditor editor = default!;
        await client.WaitPost(() =>
        {
            var lobby = ((LobbyState) states.CurrentState).Lobby!;
            lobby.SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
            profile = Children(lobby).OfType<HumanoidProfileEditor>().Single();
            editor = profile.FindControl<WolfgateGenitalEditor>("GenitalEditor");
            editor.SetProfile(GenitalProfile.Empty.WithVagina(new VaginaProfile(VaginaHuman)));
        });
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            var button = Children(profile).OfType<Button>().Single(b => b.Name == "NsfwTabButton");
            Assert.That(button.Text, Is.EqualTo("NSFW"));
            WGButtonTestInput.Click(button);
        });
        await pair.RunTicksSync(4);
        await client.WaitAssertion(() => WGButtonTestInput.Toggle(editor.FindControl<CheckBox>("FertileCheck"), true));
        await pair.RunTicksSync(3);
        await client.WaitAssertion(() =>
        {
            editor.FindControl<Slider>("ChanceSlider").Value = 37;
            WGButtonTestInput.Toggle(editor.FindControl<CheckBox>("AnalRoute"), true);
            WGButtonTestInput.Toggle(editor.FindControl<CheckBox>("OralRoute"), true);
            WGButtonTestInput.Toggle(editor.FindControl<CheckBox>("CanKnotCheck"), true);
            WGButtonTestInput.Toggle(editor.FindControl<CheckBox>("CanBeKnottedCheck"), true);
            WGButtonTestInput.Toggle(editor.FindControl<CheckBox>("LayEggsCheck"), true);
            var shells = editor.FindControl<OptionButton>("EggColorChoice");
            Assert.That(shells.VisibleInTree, Is.True);
            Assert.That(shells.ItemCount, Is.EqualTo(Enum.GetValues<EggColor>().Length));
            Pick("EggsFromChoice", 5);
            Assert.That(editor.FindControl<OptionButton>("EggsToChoice").SelectedId, Is.EqualTo(5), "It takes the other end along.");
            Pick("EggsToChoice", 8);
            Pick("EggSizeChoice", (int) EggSize.Large);
            Assert.That(profile.Profile!.Genitals is { EggsFrom: 5, EggsTo: 8, EggSize: EggSize.Large }, Is.True);

            void Pick(string name, int id)
            {
                var button = editor.FindControl<OptionButton>(name);
                Assert.That(button.VisibleInTree, Is.True, name);
                Assert.That(Enumerable.Range(0, button.ItemCount).Select(button.GetItemId), Does.Contain(id), name);
                // The list opens in a popup that needs frames to lay out, so this raises what its buttons do.
                var chosen = typeof(OptionButton).GetField(nameof(OptionButton.OnItemSelected), BindingFlags.Instance | BindingFlags.NonPublic);
                ((Action<OptionButton.ItemSelectedEventArgs>) chosen!.GetValue(button))!.Invoke(new OptionButton.ItemSelectedEventArgs(id, button));
            }

            var choice = editor.FindControl<OptionButton>("FluidChoice");
            Assert.That(choice.VisibleInTree, Is.True);
            Assert.That(choice.ItemCount, Is.EqualTo(2));
            Assert.That(choice.GetItemId(1), Is.EqualTo((int) EjaculateType.Clear));
            Assert.That(choice.SelectedId, Is.EqualTo((int) EjaculateType.Cum));
            var slider = Children(editor).OfType<Slider>().Single(c => c.Name == "sensitivity");
            Assert.That(slider.VisibleInTree, Is.True);
            Assert.That(slider.Value, Is.EqualTo(100));
            slider.Value = 75;
            foreach (var key in new[] { "expression", "voice", "motion", "style" })
                Assert.That(Children(editor).OfType<OptionButton>().Single(o => o.Name == $"Reaction{key}").VisibleInTree, Is.True, key);
            foreach (var key in new[] { "SpeciesReaction", "AutoEmotes" })
            {
                var toggle = Children(editor).OfType<CheckBox>().Single(o => o.Name == key);
                Assert.That(toggle.VisibleInTree, Is.True, key);
                Assert.That(toggle.Pressed, Is.False, key);
                WGButtonTestInput.Toggle(toggle, true);
            }
            Children(editor).OfType<Slider>().Single(o => o.Name == "PauseAt").Value = 80;
            var anatomy = profile.Profile!.Genitals;
            Assert.That(anatomy.Physiology.Reactions.Species && anatomy.Physiology.Reactions.Emotes, Is.True);
            Assert.That(anatomy.Physiology.Reactions.PauseAt, Is.EqualTo(80));
            Assert.That(anatomy.Physiology.Sensitivity, Is.EqualTo(75));
            Assert.That(anatomy.CanKnot && anatomy.CanBeKnotted, Is.True);
            Assert.That(anatomy.LayEggs, Is.True);
            Assert.That(anatomy.Fertile, Is.True);
            Assert.That(anatomy.PregnancyChance, Is.EqualTo(37));
            Assert.That(anatomy.Routes, Is.EqualTo(ConceptionRoute.Anal | ConceptionRoute.Oral));
        });
        await server.WaitPost(() => server.CfgMan.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, false));
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            Assert.That(editor.VisibleInTree, Is.False);
            Assert.That(Children(profile).Any(c => c.Name == "NsfwTabButton"), Is.False);
        });
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, true);
            foreach (var flag in flags)
                server.CfgMan.SetCVar(flag, false);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OvipositionLifecycle()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        foreach (var color in Enum.GetValues<EggColor>())
            Assert.That(server.ProtoMan.HasIndex(ReproductionSystem.EggPrototype(color)), Is.True, color.ToString());

        var cfg = server.CfgMan;
        var em = server.EntMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var body = player.Body;
        var system = em.System<ReproductionSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var source = EntityUid.Invalid;

        List<EntityUid> Eggs()
        {
            var eggs = new List<EntityUid>();
            var query = em.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var transform))
            {
                if (meta.EntityPrototype?.ID == "WGInertEggBlue" && transform.MapID == player.Map.MapId)
                    eggs.Add(uid);
            }
            return eggs;
        }

        await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, "WGIntimacy", "WGReproduction");
        try
        {
            await server.WaitAssertion(() =>
            {
                cfg.SetCVar(WolfgateCVars.IntimacyEnabled, true);
                cfg.SetCVar(WolfgateCVars.IntimacyClimaxEnabled, true);
                cfg.SetCVar(WolfgateCVars.IntimacyReproductionEnabled, true);
                source = GenitalConsentTestHelpers.SpawnPresentAdult(em, player.Map.GridCoords);
                GrantConsent(em, source, "WGIntimacy", "WGReproduction");
                var donor = SetMirror(em, source, penis: new GenitalOrganState { Shape = PenisHuman }, testicles: new GenitalOrganState());
                donor.SourceProfile = GenitalProfile.Empty.WithFertility(true, 100, ConceptionRoute.None);
                var recipient = SetMirror(em, body, vagina: new GenitalOrganState { Shape = VaginaHuman }, womb: true);
                recipient.SourceProfile = GenitalProfile.Empty.WithFertility(true, 100, ConceptionRoute.Vaginal)
                    .WithOviposition(true).WithEggColor(EggColor.Blue);
                Assert.That(system.CanConceive(source, body), Is.False, "No silent fallback to regular pregnancy.");
                cfg.SetCVar(WolfgateCVars.IntimacyOvipositionEnabled, true);
                Assert.That(system.Conceive(source, body, ConceptionRoute.Anal), Is.False);
                Assert.That(system.Conceive(source, body, ConceptionRoute.Vaginal), Is.True);
                Assert.That(system.Conceive(source, body, ConceptionRoute.Vaginal), Is.False);
                var clutch = em.GetComponent<PrivatePregnancyComponent>(body);
                Assert.That(clutch.Remaining, Is.EqualTo(3));
                Assert.That(clutch.NextEgg - clutch.Started, Is.EqualTo(TimeSpan.FromMinutes(5)));
                Assert.That(Eggs(), Is.Empty);
                cfg.SetCVar(WolfgateCVars.IntimacyEggMax, 1);
                clutch.Started = timing.CurTime - TimeSpan.FromMinutes(5);
                clutch.NextEgg = timing.CurTime;
            });

            for (var laid = 1; laid <= 3; laid++)
            {
                await pair.RunTicksSync(65);
                await server.WaitAssertion(() =>
                {
                    Assert.That(Eggs(), Has.Count.EqualTo(laid));
                    var transforms = em.System<SharedTransformSystem>();
                    foreach (var egg in Eggs())
                    {
                        var distance = (transforms.GetWorldPosition(egg) - transforms.GetWorldPosition(body)).Length();
                        Assert.That(distance, Is.InRange(0.5f, 1f), "The body must not cover the egg.");
                    }
                    if (laid == 3)
                        return;

                    var clutch = em.GetComponent<PrivatePregnancyComponent>(body);
                    var view = new IntimacyView();
                    system.Describe(body, view);
                    Assert.That(view.EggsRemaining, Is.EqualTo(3 - laid));
                    Assert.That(view.NextEggSeconds, Is.InRange(55, 60));
                    clutch.NextEgg = timing.CurTime;
                });
            }

            await server.WaitAssertion(() =>
            {
                Assert.That(system.Stage(body), Is.Zero);
                Assert.That(em.HasComponent<PregnancyStageComponent>(body), Is.False);
                var egg = Eggs().First();
                Assert.That(em.HasComponent<FoodComponent>(egg), Is.False);
                Assert.That(em.System<SharedHandsSystem>().TryPickupAnyHand(body, egg), Is.True);
                Assert.That(system.Conceive(source, body, ConceptionRoute.Vaginal), Is.True);
                Assert.That(system.Clear(body), Is.True);
                Assert.That(system.Conceive(source, body, ConceptionRoute.Vaginal), Is.True);
                cfg.SetCVar(WolfgateCVars.IntimacyOvipositionEnabled, false);
                Assert.That(em.HasComponent<PrivatePregnancyComponent>(body), Is.False);
                Assert.That(Eggs(), Has.Count.EqualTo(3));
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                cfg.SetCVar(WolfgateCVars.IntimacyEggMax, 12);
                cfg.SetCVar(WolfgateCVars.IntimacyOvipositionEnabled, false);
                cfg.SetCVar(WolfgateCVars.IntimacyReproductionEnabled, false);
                cfg.SetCVar(WolfgateCVars.IntimacyClimaxEnabled, false);
                cfg.SetCVar(WolfgateCVars.IntimacyEnabled, false);
            });
        }
        await pair.CleanReturnAsync();
    }

    /// <summary>How full a clutch makes a body depends on the number and size of the eggs and the size of the body.</summary>
    [TestCase(3, EggSize.Medium, 1f, 0)]
    [TestCase(4, EggSize.Medium, 1f, 1)]
    [TestCase(6, EggSize.Medium, 1f, 2)]
    [TestCase(12, EggSize.Medium, 1f, 3)]
    [TestCase(12, EggSize.Small, 1f, 2)]
    [TestCase(3, EggSize.Large, 1f, 2)]
    [TestCase(3, EggSize.Medium, 0.64f, 1)]
    [TestCase(12, EggSize.Medium, 4f, 0)]
    public void Fullness(int eggs, EggSize size, float bulk, int level)
    {
        Assert.That(ReproductionSystem.FullnessOf(eggs, size, bulk), Is.EqualTo(level));
        Assert.That(new PregnancyStageComponent { Effects = true, Fullness = (byte) level }.Speed, level == 0 ? Is.EqualTo(1f) : Is.LessThan(1f));
    }

    [Test]
    public async Task PregnancyLifecycle()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var body = player.Body;
        var system = em.System<ReproductionSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, "WGIntimacy", "WGReproduction");
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WolfgateCVars.IntimacyEnabled, true);
            server.CfgMan.SetCVar(WolfgateCVars.IntimacyClimaxEnabled, true);
            server.CfgMan.SetCVar(WolfgateCVars.IntimacyReproductionEnabled, true);
            var source = GenitalConsentTestHelpers.SpawnPresentAdult(em, player.Map.GridCoords);
            GrantConsent(em, source, "WGIntimacy", "WGReproduction");
            var donor = SetMirror(em, source, penis: new GenitalOrganState { Shape = PenisHuman }, testicles: new GenitalOrganState());
            donor.SourceProfile = GenitalProfile.Empty.WithFertility(true, 100, ConceptionRoute.None);
            var recipient = SetMirror(em, body, vagina: new GenitalOrganState { Shape = VaginaHuman }, womb: true);
            recipient.SourceProfile = GenitalProfile.Empty.WithFertility(true, 100, ConceptionRoute.Vaginal);
            Assert.That(system.Conceive(source, body, ConceptionRoute.Anal), Is.False);
            Assert.That(system.Conceive(source, body, ConceptionRoute.Vaginal), Is.True);
            Assert.That(system.Conceive(source, body, ConceptionRoute.Vaginal), Is.False);
            Assert.That(system.Stage(body), Is.EqualTo(1));
            Assert.That(recipient.VisiblePregnancyStage, Is.Zero);
            em.GetComponent<PrivatePregnancyComponent>(body).Started = timing.CurTime - TimeSpan.FromMinutes(46);
            em.DeleteEntity(source);
        });
        await pair.RunTicksSync(65);
        var clientBody = pair.ToClientUid(body);
        var visuals = pair.Client.EntMan.System<GenitalsVisualizerSystem>();
        var sprites = pair.Client.EntMan.System<SpriteSystem>();
        bool Drawn()
        {
            var sprite = pair.Client.EntMan.GetComponent<SpriteComponent>(clientBody);
            return sprites.TryGetLayer((clientBody, sprite), "Pregnant-4-belly_pregnant-4", out var layer, false)
                && layer.Visible;
        }

        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(visuals.PregnancyOverlay(clientBody)?.ID, Is.EqualTo("Pregnant-4"));
            Assert.That(Drawn(), Is.True);

            // Photos and report screenshots go to other players.
            visuals.HoldPlainView();
            Assert.That(Drawn(), Is.False, "The belly is in the photo.");
            visuals.ReleasePlainView();
            Assert.That(Drawn(), Is.True);
        });
        await server.WaitAssertion(() =>
        {
            var stage = em.GetComponent<PregnancyStageComponent>(body);
            Assert.That(stage.Speed, Is.EqualTo(0.94f).Within(0.001f));
            var movement = em.GetComponent<MovementSpeedModifierComponent>(body);
            var hunger = em.GetComponent<HungerComponent>(body);
            var before = movement.CurrentSprintSpeed;
            var drain = hunger.ActualDecayRate;
            server.CfgMan.SetCVar(WolfgateCVars.IntimacyPregnancyEffects, false);
            Assert.That(stage.Speed, Is.EqualTo(1f));
            Assert.That(before, Is.EqualTo(movement.CurrentSprintSpeed * 0.94f).Within(0.001f));
            Assert.That(drain, Is.EqualTo(hunger.ActualDecayRate * 1.3f).Within(0.001f));
            server.CfgMan.SetCVar(WolfgateCVars.IntimacyPregnancyVisuals, false);
        });
        await pair.RunTicksSync(5);
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(visuals.PregnancyOverlay(clientBody), Is.Null);
            Assert.That(Drawn(), Is.False);
        });
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, false);
            Assert.That(em.HasComponent<PregnancyStageComponent>(body), Is.False);
            Assert.That(em.HasComponent<PrivatePregnancyComponent>(body), Is.False);
            server.CfgMan.SetCVar(WolfgateCVars.IntimacyReproductionEnabled, false);
            server.CfgMan.SetCVar(WolfgateCVars.IntimacyEnabled, false);
            server.CfgMan.SetCVar(WolfgateCVars.IntimacyClimaxEnabled, false);
            server.CfgMan.SetCVar(WolfgateCVars.IntimacyPregnancyEffects, true);
            server.CfgMan.SetCVar(WolfgateCVars.IntimacyPregnancyVisuals, true);
            server.CfgMan.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, true);
        });
        await pair.CleanReturnAsync();
    }
}
