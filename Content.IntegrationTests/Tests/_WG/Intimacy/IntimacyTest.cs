using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._WG.Genitals;
using Content.Server._WG.Intimacy;
using Content.Server.Fluids.EntitySystems;
using Content.Server.Gravity;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Genitals.Profile;
using Content.Shared._WG.Intimacy;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Buckle.Components;
using Content.Shared.Climbing.Components;
using Content.Shared.Climbing.Systems;
using Content.Shared.Standing;
using Content.Shared.Gravity;
using Content.Shared.Humanoid;
using Content.Shared.Maps;
using Content.Shared.Verbs;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Map;
using static Content.IntegrationTests.Tests._WG.Genitals.GenitalTestHelpers;
using ClientPanel = Content.Client._WG.Intimacy.IntimacySystem;

namespace Content.IntegrationTests.Tests._WG.Intimacy;

/// <summary>Exercise live server switches, strict consent, reproductive eligibility and the private panel.</summary>
[TestFixture]
public sealed class IntimacyTest
{
    internal static IEnumerable<Control> Descendants(Control root) =>
        root.Children.SelectMany(child => new[] { child }.Concat(Descendants(child)));

    internal static T Find<T>(IUserInterfaceManager ui, string name) where T : Control =>
        Descendants(ui.WindowRoot.Children.Single(c => c.Name == "PrivateInteraction"))
            .OfType<T>().Single(c => c.Name == name);

    [Test]
    public async Task SwitchesAndConsent()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var cfg = server.CfgMan;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var sessions = em.System<IntimacySystem>();
        var reproduction = em.System<ReproductionSystem>();
        var anatomy = em.System<GenitalsSystem>();
        var consent = em.System<GenitalConsentSystem>();

        await server.WaitAssertion(() =>
        {
            var a = GenitalConsentTestHelpers.SpawnPresentAdult(em, map.GridCoords);
            var b = GenitalConsentTestHelpers.SpawnPresentAdult(em, map.GridCoords);
            try
            {
                GrantConsent(em, a, "WGIntimacy", "WGReproduction");
                GrantConsent(em, b);
                Assert.That(sessions.Eligible(a), Is.False);
                cfg.SetCVar(WolfgateCVars.IntimacyEnabled, true);
                Assert.That(sessions.Eligible(a), Is.True);
                Assert.That(sessions.Eligible(b), Is.False);
                GrantConsent(em, b, "WGIntimacy");
                GenitalConsentTestHelpers.SetSsd(em, b, true);
                Assert.That(sessions.Eligible(b), Is.False);
                GenitalConsentTestHelpers.SetSsd(em, b, false);
                var appearance = em.GetComponent<HumanoidAppearanceComponent>(b);
                appearance.Age = 17;
                Assert.That(sessions.Eligible(b), Is.False);
                appearance.Age = 30;
                Assert.That(sessions.Eligible(b), Is.True);

                var donor = SetMirror(em, a, penis: new GenitalOrganState { Shape = PenisHuman }, testicles: new GenitalOrganState());
                SetMirror(em, b, vagina: new GenitalOrganState { Shape = VaginaHuman }, womb: true);
                cfg.SetCVar(WolfgateCVars.IntimacyReproductionEnabled, true);
                Assert.That(reproduction.CanConceive(a, b), Is.False);
                cfg.SetCVar(WolfgateCVars.IntimacyClimaxEnabled, true);
                Assert.That(reproduction.CanConceive(a, b), Is.False);
                GrantConsent(em, b, "WGIntimacy", "WGReproduction");
                var recipient = SetMirror(em, b, vagina: new GenitalOrganState { Shape = VaginaHuman }, womb: true);
                Assert.That(reproduction.CanConceive(a, b), Is.False, "Existing characters are not opted in.");
                donor.SourceProfile = GenitalProfile.Empty.WithFertility(true, 100, ConceptionRoute.None);
                recipient.SourceProfile = GenitalProfile.Empty.WithFertility(true, 0, ConceptionRoute.All);
                Assert.That(reproduction.CanConceive(a, b), Is.False);
                recipient.SourceProfile = GenitalProfile.Empty.WithFertility(true, 45, ConceptionRoute.All);
                Assert.That(reproduction.AvailableRoutes(a, b), Is.EqualTo(ConceptionRoute.All));
                Assert.That(reproduction.AllowsRoute(a, b, ConceptionRoute.All), Is.False);
                Assert.That(reproduction.AllowsRoute(a, b, ConceptionRoute.None), Is.False);
                recipient.SourceProfile = recipient.SourceProfile.WithFertility(true, 45, ConceptionRoute.Anal);
                Assert.That(reproduction.AllowsRoute(a, b, ConceptionRoute.Anal), Is.True);
                Assert.That(reproduction.AllowsRoute(a, b, ConceptionRoute.Oral), Is.False);
                Assert.That(reproduction.AllowsRoute(a, b, ConceptionRoute.Vaginal), Is.False);
                recipient.SourceProfile = recipient.SourceProfile.WithFertility(true, 45, ConceptionRoute.All);
                Assert.That(reproduction.CanConceive(a, b), Is.True);
                recipient.Lost = GenitalSlotFlags.Womb;
                Assert.That(reproduction.CanConceive(a, b), Is.False);
                recipient.Lost = GenitalSlotFlags.None;

                cfg.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, false);
                Assert.That(anatomy.AnatomyEnabled, Is.False);
                Assert.That(anatomy.CanReceiveAnatomy(null, b), Is.False);
                Assert.That(consent.CanExamine(a, b), Is.False);
                Assert.That(sessions.Eligible(a), Is.False);
                Assert.That(reproduction.CanConceive(a, b), Is.False);
                Assert.That(recipient.Womb, Is.False);
                cfg.SetCVar(WolfgateCVars.AnatomyEnabled, false);
                cfg.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, true);
                Assert.That(anatomy.AnatomyEnabled, Is.False);
            }
            finally
            {
                cfg.SetCVar(WolfgateCVars.IntimacyReproductionEnabled, false);
                cfg.SetCVar(WolfgateCVars.IntimacyClimaxEnabled, false);
                cfg.SetCVar(WolfgateCVars.IntimacyEnabled, false);
                cfg.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, true);
                cfg.SetCVar(WolfgateCVars.AnatomyEnabled, true);
                em.DeleteEntity(a);
                em.DeleteEntity(b);
            }
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("ADTSofaBlackMiddle", PositionChange.Recline)]
    [TestCase("Bed", PositionChange.Bed)]
    [TestCase("Table", PositionChange.Table)]
    public async Task NearbyFurniture(string prototype, PositionChange move)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var panel = pair.Client.EntMan.System<ClientPanel>();
        var loc = server.ResolveDependency<ILocalizationManager>();
        var verbs = em.System<SharedVerbSystem>();
        EntityUid furniture = default;

        try
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyEnabled, true);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyPositions, true);
            });
            await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, "WGIntimacy");
            await server.WaitPost(() =>
            {
                furniture = em.SpawnAttachedTo(prototype, player.Map.GridCoords);
                if (move == PositionChange.Table)
                {
                    // The single-tile test grid needs an adjacent tile to climb from.
                    var grid = player.Map.Grid;
                    em.System<SharedMapSystem>().SetTile(grid.Owner, grid.Comp, new Vector2i(1, 0), player.Map.Tile.Tile);
                    em.System<GravitySystem>().EnableGravity(grid.Owner, em.EnsureComponent<GravityComponent>(grid.Owner));
                    var obstacle = em.GetComponent<TransformComponent>(furniture).Coordinates;
                    em.System<SharedTransformSystem>().SetCoordinates(player.Body, obstacle.Offset(Vector2.UnitX * 1.15f));
                    em.System<SharedGravitySystem>().RefreshWeightless(player.Body);
                }
                var verb = verbs.GetLocalVerbs(player.Body, player.Body, typeof(InteractionVerb))
                    .Single(v => v.Text == loc.GetString("wg-intimacy-self"));
                verbs.ExecuteVerb(verb, player.Body, player.Body);
            });
            await GenitalConsentTestHelpers.WaitFor(pair, () => panel.IsOpen, "private panel");
            var idle = panel.Revision;
            if (move == PositionChange.Table)
            {
                await server.WaitAssertion(() =>
                {
                    var climb = em.System<ClimbSystem>();
                    var table = em.GetComponent<ClimbableComponent>(furniture);
                    Assert.That(climb.CanVault(table, player.Body, furniture, out _), Is.True,
                        "Normal climbing keeps its longer reach.");
                    em.System<IntimacySystem>().Handle(player.Session, new IntimacyRequest(idle,
                        IntimacyCommand.Position, position: PositionChange.Table));
                });
                await pair.RunTicksSync(20); // Let the half-second posture cooldown expire before trying again.
                Assert.That(panel.Revision, Is.EqualTo(idle), "The panel must reject a table more than a tile away.");
                await server.WaitAssertion(() =>
                {
                    var obstacle = em.GetComponent<TransformComponent>(furniture).Coordinates;
                    em.System<SharedTransformSystem>().SetCoordinates(player.Body, obstacle.Offset(Vector2.UnitX));
                    Assert.That(em.System<ClimbSystem>().CanVault(em.GetComponent<ClimbableComponent>(furniture),
                        player.Body, furniture, out _), Is.True);
                });
            }
            await pair.Client.WaitPost(() => pair.Client.EntMan.EntityNetManager!.SendSystemNetworkMessage(
                new IntimacyRequest(idle, IntimacyCommand.Position, position: move)));
            await GenitalConsentTestHelpers.WaitFor(pair, () => panel.Revision > idle, prototype);
            if (move == PositionChange.Table)
            {
                await pair.RunTicksSync(115);
                await server.WaitAssertion(() => Assert.That(em.GetComponent<ClimbingComponent>(player.Body).IsClimbing,
                    Is.True));
            }
            else
            {
                await server.WaitAssertion(() =>
                {
                    Assert.That(em.GetComponent<BuckleComponent>(player.Body).BuckledTo, Is.EqualTo(furniture));
                    Assert.That(em.GetComponent<StandingStateComponent>(player.Body).CurrentState,
                        Is.EqualTo(StandingState.Lying));
                });
            }
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyPositions, false);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyEnabled, false);
            });
        }
        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task SearchAndAdjustProposal(bool custom)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var panel = client.EntMan.System<ClientPanel>();
        var loc = server.ResolveDependency<ILocalizationManager>();
        var verbs = em.System<SharedVerbSystem>();

        async Task Select(string field, string key)
        {
            await client.WaitAssertion(() => WGButtonTestInput.Click(Find<OptionButton>(ui, field)));
            await pair.RunTicksSync(3);
            await client.WaitAssertion(() =>
            {
                var buttons = Descendants(ui.ModalRoot).OfType<Button>().Where(b => b.VisibleInTree).ToArray();
                Assert.That(buttons.Select(b => b.Text), Does.Contain(loc.GetString(key)), field);
                WGButtonTestInput.Click(buttons.Single(b => b.Text == loc.GetString(key)));
            });
            await pair.RunTicksSync(3);
        }

        try
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyEnabled, true);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyPhysiology, custom);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyPositions, custom);
                var grid = player.Map.Grid.Owner;
                em.System<GravitySystem>().EnableGravity(grid, em.EnsureComponent<GravityComponent>(grid));
                em.System<SharedGravitySystem>().RefreshWeightless(player.Body);
            });
            // Let the zero-gravity bob finish before measuring the interaction's sprite offset.
            await pair.RunTicksSync(135);
            await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, "WGIntimacy");
            await server.WaitPost(() =>
            {
                var anatomy = SetMirror(em, player.Body, penis: new GenitalOrganState { Shape = PenisHuman, Step = 1, LengthCm = 15 },
                    vagina: custom ? new GenitalOrganState { Shape = VaginaHuman, Step = 1 } : null);
                anatomy.SourceProfile = GenitalProfile.Empty.WithPhysiology(new InteractionPhysiology
                    { Sensitivity = 50, PreferredIntensity = InteractionIntensity.Gentle, DecayPerMinute = 60 });
                if (custom)
                    em.SpawnAttachedTo("Chair", player.Map.GridCoords);
                var verb = verbs.GetLocalVerbs(player.Body, player.Body, typeof(InteractionVerb))
                    .Single(v => v.Text == loc.GetString("wg-intimacy-self"));
                verbs.ExecuteVerb(verb, player.Body, player.Body);
            });
            await GenitalConsentTestHelpers.WaitFor(pair, () => panel.IsOpen, "private panel");
            await pair.RunTicksSync(3);
            if (custom)
            {
                await Select("Position", "wg-intimacy-position-Sit");
                await GenitalConsentTestHelpers.WaitFor(pair,
                    () => em.GetComponent<BuckleComponent>(player.Body).Buckled, "sitting on chair");
                await server.WaitAssertion(() => Assert.That(em.GetComponent<StandingStateComponent>(player.Body).CurrentState,
                    Is.EqualTo(StandingState.Standing)));
                await pair.RunTicksSync(45);
                await Select("Position", "wg-intimacy-position-Leave");
                await GenitalConsentTestHelpers.WaitFor(pair,
                    () => !em.GetComponent<BuckleComponent>(player.Body).Buckled, "leaving chair");
                await pair.RunTicksSync(40);
                await Select("Position", "wg-intimacy-position-Lie");
                await GenitalConsentTestHelpers.WaitFor(pair,
                    () => em.GetComponent<StandingStateComponent>(player.Body).CurrentState == StandingState.Lying, "lying down");
                await pair.RunTicksSync(40);
                await Select("Position", "wg-intimacy-position-Stand");
                await pair.RunTicksSync(110);
                await server.WaitAssertion(() => Assert.That(em.GetComponent<StandingStateComponent>(player.Body).CurrentState,
                    Is.EqualTo(StandingState.Standing)));
            }
            var idle = panel.Revision;
            if (custom)
            {
                await client.WaitPost(() =>
                {
                    var window = ui.WindowRoot.Children.Single(c => c.Name == "PrivateInteraction");
                    window.SetSize = window.MinSize;
                });
                await pair.RunTicksSync(3);
            }
            await client.WaitAssertion(() =>
            {
                Assert.That(Find<Button>(ui, "ResetFilters").Disabled, Is.True);
            });
            await Select("ActionGroup", "wg-intimacy-group-Intimate");
            await client.WaitAssertion(() =>
            {
                Assert.That(Find<OptionButton>(ui, "ActionGroup").SelectedId, Is.EqualTo((int) IntimacyGroup.Intimate + 1));
                Find<LineEdit>(ui, "ActionSearch").SetText("unmatched-query", true);
                Assert.That(Find<Label>(ui, "MatchCount").Text, Does.StartWith("0 /"));
                Assert.That(Find<Button>(ui, "ResetFilters").Disabled, Is.False);
                WGButtonTestInput.Click(Find<Button>(ui, "ResetFilters"));
            });
            await pair.RunTicksSync(3);
            await client.WaitAssertion(() =>
            {
                Assert.That(Find<OptionButton>(ui, "ActionGroup").SelectedId, Is.Zero);
                Assert.That(Find<LineEdit>(ui, "ActionSearch").Text, Is.Empty);
                Assert.That(Find<Button>(ui, "ResetFilters").Disabled, Is.True);
            });
            await Select("TargetRegion", "wg-intimacy-region-Groin");
            await Select("ActionGroup", "wg-intimacy-group-Intimate");
            await client.WaitAssertion(() => Find<LineEdit>(ui, "ActionSearch")
                .SetText(loc.GetString("wg-intimacy-region-Groin") + " " + loc.GetString("wg-intimacy-contact"), true));
            await pair.RunTicksSync(3);
            await client.WaitAssertion(() =>
            {
                var window = ui.WindowRoot.Children.Single(c => c.Name == "PrivateInteraction");
                Assert.That(Descendants(window).Any(c => c.Name is "WGManualContact" or "WGMassage"), Is.False);
            });
            await pair.RunTicksSync(3);
            await client.WaitAssertion(() =>
            {
                Assert.That(Find<Button>(ui, custom ? "IntensityGentle" : "IntensityNormal").Pressed, Is.True);
                WGButtonTestInput.Click(Find<Button>(ui, "PaceQuick"));
                WGButtonTestInput.Click(Find<Button>(ui, "IntensityStrong"));
            });
            await pair.RunTicksSync(3);
            if (custom)
                await Select("MyFocus", "wg-intimacy-site-Vagina");
            var clientBody = pair.ToClientUid(player.Body);
            var position = Vector2.Zero;
            var rotation = Angle.Zero;
            await client.WaitAssertion(() =>
            {
                Assert.That(panel.Revision, Is.EqualTo(idle));
                var list = Find<ScrollContainer>(ui, "ActionList");
                Assert.That(list.Height, Is.GreaterThan(100));
                var right = list.GlobalPosition.X + list.Width;
                Assert.That(Find<Button>(ui, "ResetFilters").GlobalRect.Right, Is.LessThanOrEqualTo(right + 1));
                Assert.That(Find<Button>(ui, "IntensityStrong").GlobalRect.Right, Is.LessThanOrEqualTo(right + 1));
                Assert.That(Find<ContainerButton>(ui, "WGIntimateContact").ToolTip,
                    Does.Contain(loc.GetString("wg-intimacy-own")));
                var sprite = client.EntMan.GetComponent<SpriteComponent>(clientBody);
                position = sprite.Offset;
                rotation = sprite.Rotation;
                if (custom)
                    Find<LineEdit>(ui, "ActionSearch").ForceSubmitText();
                else
                    WGButtonTestInput.Click(Find<ContainerButton>(ui, "WGIntimateContact"));
            });
            await GenitalConsentTestHelpers.WaitFor(pair, () => panel.Revision > idle, "the customized action");
            await pair.RunTicksSync(5);
            await client.WaitAssertion(() =>
            {
                var chat = ui.GetUIController<ChatUIController>().History;
                var strong = chat.Last(entry => entry.Msg.MessageColorOverride == IntimacySceneTest.Strong).Msg;
                Assert.That(Find<RichTextLabel>(ui, "ActionDescription").GetMessage(), Does.Contain("[bold]"));
                Assert.That(Find<Button>(ui, "PaceQuick").Pressed, Is.True);
                Assert.That(strong.WrappedMessage, Does.StartWith("[font size=14][bold]").And.EndWith("[/bold][/font]"));
                var sprite = client.EntMan.GetComponent<SpriteComponent>(clientBody);
                var layers = sprite.AllLayers.OfType<SpriteComponent.Layer>().ToArray();
                var before = layers.Select(layer => (layer.Offset, layer.Rotation, layer.Color)).ToArray();
                Assert.That(before, Is.Not.Empty);
                panel.FrameUpdate(1f / 30f);
                Assert.That(layers.Select(layer => (layer.Offset, layer.Rotation, layer.Color)), Is.EqualTo(before));
                if (custom)
                {
                    Assert.That(Vector2.Distance(sprite.Offset, position), Is.InRange(0.00001f, 0.05001f));
                    // It sways up to one degree to either side, and may have been swaying when it was first read.
                    Assert.That(System.Math.Abs((sprite.Rotation - rotation).Theta),
                        Is.InRange(0.00001, Angle.FromDegrees(2).Theta));
                }
                else
                {
                    Assert.That(sprite.Offset, Is.EqualTo(position));
                    Assert.That(sprite.Rotation, Is.EqualTo(rotation));
                }
            });
            await GenitalConsentTestHelpers.WaitFor(pair,
                () => em.GetComponent<GenitalsComponent>(player.Body).Arousal > 0, "the first action tick");
            await server.WaitAssertion(() =>
                Assert.That(em.GetComponent<GenitalsComponent>(player.Body).Arousal, Is.EqualTo(custom ? 3 : 6)));
            var active = panel.Revision;
            await client.WaitAssertion(() => WGButtonTestInput.Click(Find<Button>(ui, "DecisionStop")));
            await GenitalConsentTestHelpers.WaitFor(pair, () => panel.Revision > active, "stop");
            await pair.RunTicksSync(45);
            await client.WaitAssertion(() =>
            {
                var sprite = client.EntMan.GetComponent<SpriteComponent>(clientBody);
                // The sprite eases back over some ticks and frames.
                for (var frame = 0; frame < 90 && (frame == 0 || sprite.Rotation != rotation || sprite.Offset != position); frame++)
                {
                    panel.FrameUpdate(1f / 30f);
                }

                Assert.That(sprite.Offset, Is.EqualTo(position));
                Assert.That(sprite.Rotation, Is.EqualTo(rotation));
            });
            if (custom)
            {
                await pair.RunTicksSync(65);
                await server.WaitAssertion(() =>
                    Assert.That(em.GetComponent<GenitalsComponent>(player.Body).Arousal, Is.LessThan(3)));
            }
            await client.WaitAssertion(() => WGButtonTestInput.Click(Find<Button>(ui, "EndSession")));
            await GenitalConsentTestHelpers.WaitFor(pair, () => !panel.IsOpen, "session close");
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyEnabled, false);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyPositions, false);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyPhysiology, false);
            });
        }
        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task WorldDestinationRechecksCapacityAndSpendsOnlyTransferredUnits(bool floor)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var body = player.Body;
        var panel = pair.Client.EntMan.System<ClientPanel>();
        var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
        var verbs = em.System<SharedVerbSystem>();
        var solutions = em.System<SharedSolutionContainerSystem>();
        var sessions = em.System<IntimacySystem>();
        var loc = server.ResolveDependency<ILocalizationManager>();
        NetEntity vessel = default;
        Solution glass = null;

        async Task Send(IntimacyRequest request)
        {
            await pair.Client.WaitPost(() => pair.Client.EntMan.EntityNetManager!.SendSystemNetworkMessage(request));
            await pair.RunTicksSync(5);
        }

        try
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyEnabled, true);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyClimaxEnabled, true);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyFluids, true);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyPhysiology, true);
            });
            await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, "WGIntimacy", "WGIntimacyFluids");
            await server.WaitAssertion(() =>
            {
                var anatomy = SetMirror(em, body, penis: new GenitalOrganState { Shape = PenisHuman, Step = 1, LengthCm = 15 },
                    testicles: new GenitalOrganState(), vagina: new GenitalOrganState { Shape = VaginaHuman, Step = 1 });
                anatomy.SourceProfile = GenitalProfile.Empty.WithPhysiology(new InteractionPhysiology
                    { Capacity = 5, ProductionPerMinute = 0 });
                Assert.That(em.System<SharedArousalSystem>().SetArousal((body, anatomy), 100), Is.True);
                var item = em.SpawnAttachedTo("DrinkGlass", player.Map.GridCoords);
                vessel = em.GetNetEntity(item);
                Assert.That(sessions.ReachableVessel(body, item), Is.True);
                Assert.That(solutions.TryGetRefillableSolution(item, out _, out glass), Is.True);
                Assert.That(sessions.NearbyViewer(body, item, item), Is.False);
                var verb = verbs.GetLocalVerbs(body, body, typeof(InteractionVerb))
                    .Single(v => v.Text == loc.GetString("wg-intimacy-self"));
                verbs.ExecuteVerb(verb, body, body);
            });
            await GenitalConsentTestHelpers.WaitFor(pair, () => panel.IsOpen, "private panel");
            await server.WaitPost(() => sessions.Pleasure(body)!.Adjust(10000));
            var idle = panel.Revision;
            await Send(new IntimacyRequest(idle, IntimacyCommand.Start, "WGIntimateContact"));
            Assert.That(panel.Revision, Is.EqualTo(idle), "A dual anatomy requires a single focus.");
            await Send(new IntimacyRequest(idle, IntimacyCommand.Start, "WGIntimateContact", focus: GenitalSlotFlags.Vagina));
            await GenitalConsentTestHelpers.WaitFor(pair, () => panel.Revision > idle, "chosen focus");
            await pair.RunTicksSync(4);
            var active = panel.Revision;
            await pair.Client.WaitAssertion(() =>
                Assert.That(Find<OptionButton>(ui, "ClimaxDestination").ItemCount, Is.EqualTo(5)));
            if (floor)
            {
                await server.WaitAssertion(() =>
                {
                    var turf = em.System<TurfSystem>();
                    var tile = turf.GetTileRef(em.GetComponent<TransformComponent>(body).Coordinates)!.Value;
                    var puddles = em.System<PuddleSystem>();
                    var reserve = em.GetComponent<PrivateReserveComponent>(body);
                    var request = new IntimacyRequest(active, IntimacyCommand.FinishOnFloor);
                    reserve.Units = 0;
                    sessions.Handle(player.Session, request);
                    Assert.That(puddles.TryGetPuddle(tile, out _), Is.False);
                    Assert.That(em.GetComponent<GenitalsComponent>(body).Arousal, Is.EqualTo(100));
                    reserve.Units = 4;
                    sessions.Handle(player.Session, request);
                    sessions.Handle(player.Session, request);
                    Assert.That(puddles.TryGetPuddle(tile, out var puddle), Is.True);
                    Assert.That(solutions.TryGetSolution(puddle, "puddle", out _, out var mix), Is.True);
                    Assert.That(mix.GetTotalPrototypeQuantity("WGCum").Int(), Is.EqualTo(4));
                    Assert.That(reserve.Units, Is.Zero);
                    Assert.That(em.GetComponent<GenitalsComponent>(body).Arousal, Is.EqualTo(50));
                    Assert.That(em.HasComponent<PrivateFluidComponent>(body), Is.False);
                    Assert.That(glass.Volume.Int(), Is.Zero);
                });
                await pair.RunTicksSync(5);
                await pair.Client.WaitAssertion(() =>
                {
                    var overlay = pair.Client.ResolveDependency<Robust.Client.Graphics.IOverlayManager>()
                        .GetOverlay<Content.Client._WG.Intimacy.InteractionOverlay>();
                    var pour = overlay.Cues.Single(c => c.Cue.Effect == InteractionEffect.Pour);
                    Assert.That(pour.Cue.Surface, Is.EqualTo(InteractionSurface.Floor));
                    Assert.That(pour.Cue.Bursts, Is.EqualTo(2));
                });
            }
            else
            {
                await server.WaitPost(() => glass.AddReagent("Water", glass.AvailableVolume));
                await Send(new IntimacyRequest(active, IntimacyCommand.FillVessel, vessel: vessel));
                await server.WaitAssertion(() =>
                {
                    Assert.That(em.GetComponent<GenitalsComponent>(body).Arousal, Is.EqualTo(100));
                    Assert.That(em.GetComponent<PrivateReserveComponent>(body).Units, Is.EqualTo(5));
                    Assert.That(em.HasComponent<PrivateFluidComponent>(body), Is.False);
                    glass.RemoveReagent("Water", 2);
                });
                await Send(new IntimacyRequest(active, IntimacyCommand.FillVessel, vessel: vessel));
                await GenitalConsentTestHelpers.WaitFor(pair, () => panel.Revision > active, "container transfer");
                await server.WaitAssertion(() =>
                {
                    Assert.That(glass.GetTotalPrototypeQuantity("WGCum").Int(), Is.EqualTo(2));
                    Assert.That(em.GetComponent<PrivateReserveComponent>(body).Units, Is.EqualTo(3));
                    Assert.That(em.GetComponent<GenitalsComponent>(body).Arousal, Is.EqualTo(50));
                    Assert.That(em.HasComponent<PrivateFluidComponent>(body), Is.False);
                    server.CfgMan.SetCVar(WolfgateCVars.IntimacyFluids, false);
                    Assert.That(glass.GetTotalPrototypeQuantity("WGCum").Int(), Is.Zero);
                    Assert.That(glass.GetTotalPrototypeQuantity("Water").Int(), Is.EqualTo(28));
                });
            }
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyPhysiology, false);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyFluids, false);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyClimaxEnabled, false);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyEnabled, false);
            });
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MasterClosesOpenPanel()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var panel = pair.Client.EntMan.System<ClientPanel>();
        var verbs = server.EntMan.System<SharedVerbSystem>();
        var loc = server.ResolveDependency<ILocalizationManager>();
        try
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WolfgateCVars.IntimacyEnabled, true));
            await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, "WGIntimacy");
            await server.WaitAssertion(() =>
            {
                var body = SetMirror(server.EntMan, player.Body,
                    penis: new GenitalOrganState { Shape = PenisHuman, Step = 1, LengthCm = 15 });
                Assert.That(server.EntMan.System<SharedArousalSystem>().SetArousal((player.Body, body), 100), Is.True);
                var verb = verbs.GetLocalVerbs(player.Body, player.Body, typeof(InteractionVerb))
                    .Single(v => v.Text == loc.GetString("wg-intimacy-self"));
                verbs.ExecuteVerb(verb, player.Body, player.Body);
            });
            await GenitalConsentTestHelpers.WaitFor(pair, () => panel.IsOpen, "private panel");
            var initial = panel.Revision;
            var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
            await pair.RunTicksSync(3);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(Find<ContainerButton>(ui, "TabBoundaries").VisibleInTree, Is.True);
                Assert.That(Find<ContainerButton>(ui, "WGIntimateContact").Width, Is.GreaterThan(120));
                WGButtonTestInput.Click(Find<ContainerButton>(ui, "StarWGIntimateContact"));
            });
            await pair.RunTicksSync(2);
            await pair.Client.WaitAssertion(() => WGButtonTestInput.Click(Find<ContainerButton>(ui, "TabFavorites")));
            await pair.RunTicksSync(2);
            await pair.Client.WaitAssertion(() =>
            {
                var action = Find<ContainerButton>(ui, "WGIntimateContact");
                Assert.That(Descendants(ui.WindowRoot.Children.Single(c => c.Name == "PrivateInteraction"))
                    .Any(c => c.Name == "WGMassage"), Is.False);
                WGButtonTestInput.Click(action);
            });
            await GenitalConsentTestHelpers.WaitFor(pair, () => panel.Revision > initial, "the solo interaction");
            var active = panel.Revision;
            await pair.RunTicksSync(2);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(Find<Button>(ui, "DecisionStop").VisibleInTree, Is.True);
                Assert.That(Find<Button>(ui, "EndSession").VisibleInTree, Is.True);
            });
            await pair.Client.WaitPost(() => pair.Client.EntMan.EntityNetManager!.SendSystemNetworkMessage(
                new IntimacyRequest(active, IntimacyCommand.Climax)));
            await pair.RunTicksSync(5);
            await server.WaitAssertion(() => Assert.That(server.EntMan.GetComponent<GenitalsComponent>(player.Body).Arousal,
                Is.EqualTo(100), "Disabled climax must ignore a direct request."));
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyClimaxEnabled, true);
                server.EntMan.System<IntimacySystem>().Pleasure(player.Body)!.Adjust(10000);
            });
            await pair.Client.WaitPost(() => pair.Client.EntMan.EntityNetManager!.SendSystemNetworkMessage(
                new IntimacyRequest(initial, IntimacyCommand.Climax)));
            await pair.RunTicksSync(5);
            Assert.That(panel.Revision, Is.EqualTo(active), "The old request must not finish the new action.");
            await pair.Client.WaitPost(() => pair.Client.EntMan.EntityNetManager!.SendSystemNetworkMessage(
                new IntimacyRequest(active, IntimacyCommand.Climax)));
            await GenitalConsentTestHelpers.WaitFor(pair, () => panel.Revision > active, "climax");
            await server.WaitAssertion(() => Assert.That(server.EntMan.GetComponent<GenitalsComponent>(player.Body).Arousal,
                Is.EqualTo(50)));
            await pair.RunTicksSync(3);
            await pair.Client.WaitAssertion(() => WGButtonTestInput.Click(Find<ContainerButton>(ui, "TabRecent")));
            await pair.RunTicksSync(2);
            await pair.Client.WaitAssertion(() =>
                Assert.That(Find<ContainerButton>(ui, "WGIntimateContact").VisibleInTree, Is.True));
            await pair.Client.WaitAssertion(() => WGButtonTestInput.Click(Find<ContainerButton>(ui, "TabBoundaries")));
            await pair.RunTicksSync(2);
            var idle = panel.Revision;
            await pair.Client.WaitAssertion(() => WGButtonTestInput.Click(Find<CheckBox>(ui, "AllowInternal")));
            await GenitalConsentTestHelpers.WaitFor(pair, () => panel.Revision > idle, "save boundary");
            await pair.Client.WaitAssertion(() => WGButtonTestInput.Click(Find<Button>(ui, "EndSession")));
            await pair.RunTicksSync(6);
            await server.WaitPost(() =>
            {
                var open = verbs.GetLocalVerbs(player.Body, player.Body, typeof(InteractionVerb))
                    .Single(v => v.Text == loc.GetString("wg-intimacy-self"));
                verbs.ExecuteVerb(open, player.Body, player.Body);
            });
            await GenitalConsentTestHelpers.WaitFor(pair, () => panel.IsOpen, "reopen settings");
            await pair.RunTicksSync(3);
            await pair.Client.WaitAssertion(() => WGButtonTestInput.Click(Find<ContainerButton>(ui, "TabFavorites")));
            await pair.RunTicksSync(2);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(Find<ContainerButton>(ui, "WGIntimateContact").VisibleInTree, Is.True);
                WGButtonTestInput.Click(Find<ContainerButton>(ui, "TabBoundaries"));
            });
            await pair.RunTicksSync(2);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(Find<CheckBox>(ui, "AllowInternal").Pressed, Is.False);
                pair.Client.CfgMan.SetCVar(InteractionPreferences.BlockedGroups, 0);
                pair.Client.CfgMan.SetCVar(InteractionPreferences.Favorites, string.Empty);
            });
            await server.WaitPost(() => server.CfgMan.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, false));
            await GenitalConsentTestHelpers.WaitFor(pair, () => !panel.IsOpen, "master switch to close panel");
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyClimaxEnabled, false);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyEnabled, false);
                server.CfgMan.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, true);
            });
        }
        await pair.CleanReturnAsync();
    }
}
