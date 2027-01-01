using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._WG.Intimacy;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Server.Atmos.Components;
using Content.Shared._Shitmed.Body.Components;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Intimacy;
using Content.Shared.ActionBlocker;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.CombatMode;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Temperature.Components;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using static Content.IntegrationTests.Tests._WG.Genitals.GenitalTestHelpers;

namespace Content.IntegrationTests.Tests._WG.Intimacy;

/// <summary>Session rules around the actions: sharing, blocks, limits, keys and friendly gestures.</summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class IntimacySessionTest : IntimacySceneTest
{
    private static readonly string[] Reproductive = { "WGIntimacy", "WGReproduction" };

    [Test]
    public Task PartnerKey() => Run(new SceneSetup { Equipment = true }, async () =>
    {
        var gear = Em.System<InteractionGearSystem>();
        var hands = Em.System<SharedHandsSystem>();
        var inventory = Em.System<InventorySystem>();
        EntityUid key = default;
        await Pair.Server.WaitAssertion(() =>
        {
            key = Em.SpawnAttachedTo("WGInteractionKey", Player.Map.GridCoords);
            var belt = Em.SpawnAttachedTo("WGInteractionBelt", Player.Map.GridCoords);
            Assert.That(inventory.TryEquip(Target, belt, "belt", silent: true), Is.True);
            Assert.That(hands.TryPickupAnyHand(Target, key), Is.True);
        });
        await PlayerSends(IntimacyCommand.Lock);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(hands.TryDrop(Target, key), Is.True);
            var wrong = Em.SpawnAttachedTo("WGInteractionKey", Player.Map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(Source, wrong), Is.True);
            Sessions.Handle(Partner, new IntimacyRequest(Panel.Revision, IntimacyCommand.UnlockPartner));
            Assert.That(gear.Locked(Target), Is.True);
            Assert.That(hands.TryDrop(Source, wrong), Is.True);
            Assert.That(hands.TryPickupAnyHand(Source, key), Is.True);
        });
        await PartnerSends(IntimacyCommand.UnlockPartner);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(gear.Locked(Target), Is.False);
            Assert.That(hands.TryDrop(Source, key), Is.True);
            Assert.That(hands.TryPickupAnyHand(Target, key), Is.True);
        });
        await PlayerSends(IntimacyCommand.Lock);
        await Pair.Server.WaitPost(() => Em.System<SharedCombatModeSystem>().SetInCombatMode(Target, true));
        await Pair.RunTicksSync(Second * 2);
        Assert.That(Panel.IsOpen, Is.False);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(gear.Locked(Target), Is.True);
            Assert.That(inventory.TryUnequip(Target, "belt", silent: true), Is.False);
            Em.System<SharedCombatModeSystem>().SetInCombatMode(Target, false);
            Assert.That(gear.Locked(Target), Is.True);
            Em.DeleteEntity(key);
        });
        await Pair.RunTicksSync(Second * 2);
        await Pair.Server.WaitAssertion(() => Assert.That(gear.Locked(Target), Is.False));
    });

    [Test]
    public Task RoundBlock() => Run(new SceneSetup(), async () =>
    {
        await Pair.RunTicksSync(3);
        await Pair.Client.WaitAssertion(() => WGButtonTestInput.Click(Find<WGWarnButton>("BlockRound")));
        await Pair.RunTicksSync(5);
        await Pair.Client.WaitAssertion(() =>
        {
            Assert.That(Panel.IsOpen, "One press only asks.");
            var block = Find<WGWarnButton>("BlockRound");
            Assert.That(block.IsArmed, "It waits for the second press.");
            block.CooldownTime = TimeSpan.Zero; // Test frames run faster than real time.
            WGButtonTestInput.Click(block);
        });
        await WaitFor(() => !Panel.IsOpen, "round block");
        await Pair.RunTicksSync(Second * 16);
        await Pair.Server.WaitAssertion(() => Assert.That(InviteVerb(), Is.Null));
    });

    /// <summary>The player who set a round block lifts it from the Boundaries page of their own panel. Nobody else can.</summary>
    [Test]
    public Task RoundBlockCanBeLifted() => Run(new SceneSetup { AdminLogs = true }, async () =>
    {
        await Pair.Server.WaitPost(() =>
        {
            foreach (var body in new[] { Source, Target })
            {
                Em.EnsureComponent<BreathingImmunityComponent>(body);
                Em.EnsureComponent<PressureImmunityComponent>(body);
                Em.EnsureComponent<TemperatureImmunityComponent>(body);
            }
        });
        var name = Pair.Server.EntMan.GetComponent<MetaDataComponent>(Source).EntityName;
        var last = Panel.Revision;
        await Pair.Client.WaitPost(() => Pair.Client.EntMan.EntityNetManager!.SendSystemNetworkMessage(
            new IntimacyRequest(last, IntimacyCommand.Block)));
        await WaitFor(() => !Panel.IsOpen, "round block");
        await Pair.RunTicksSync(Second * 16);

        // The blocked player's own panel can't lift it.
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(InviteVerb(), Is.Null);
            OpenAlone(Source);
            for (var revision = last; revision < last + 20; revision++)
            {
                for (var id = 1; id < 50; id++)
                    Sessions.Handle(Partner, new IntimacyRequest(revision, IntimacyCommand.Unblock, block: id));
            }
            for (var revision = last; revision < last + 20; revision++)
                Sessions.Handle(Partner, new IntimacyRequest(revision, IntimacyCommand.End));
            Assert.That(InviteVerb(), Is.Null, "Only the player who blocked can lift it.");
            OpenAlone(Target);
        });
        await WaitFor(() => Panel.IsOpen, "solo panel");
        await WaitFor(() => Controls().OfType<ContainerButton>().Any(tab => tab.Name == "TabBoundaries" && tab.Width > 0), "the Boundaries tab");
        await Pair.Client.WaitPost(() => WGButtonTestInput.Click(Find<ContainerButton>("TabBoundaries")));
        await WaitFor(() => Unblocks().Any(button => button.Width > 0), "the unblock row");
        await Pair.Client.WaitAssertion(() =>
        {
            var row = Unblocks().Single().Parent!;
            Assert.That(row.Children.OfType<Label>().Single().Text, Is.EqualTo(name));
            Assert.That(Headings(), Is.EqualTo(1));
            WGButtonTestInput.Click(Unblocks().Single());
        });
        await WaitFor(() => !Unblocks().Any(), "the row to go");
        await Pair.Client.WaitAssertion(() => Assert.That(Headings(), Is.Zero));
        await Pair.Client.WaitPost(() => Pair.Client.EntMan.EntityNetManager!.SendSystemNetworkMessage(
            new IntimacyRequest(Panel.Revision, IntimacyCommand.End)));
        await WaitFor(() => !Panel.IsOpen, "closing the solo panel");
        await Pair.Server.WaitAssertion(() => Assert.That(InviteVerb(), Is.Not.Null, "They can start again."));

        await Pair.Server.WaitAssertion(() =>
        {
            var logs = Pair.Server.ResolveDependency<IAdminLogManager>();
            var queued = new[] { "_logQueue", "_preRoundLogQueue" }
                .Select(field => typeof(AdminLogManager).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(logs))
                .SelectMany(queue => (IEnumerable<AdminLog>) queue!)
                .Where(log => log.Type == LogType.WGAnatomy && log.Message.Contains("unblocked private interactions with"))
                .ToArray();
            Assert.That(queued, Has.Length.EqualTo(1));
            Assert.That(queued[0].Message, Does.StartWith(Pair.Player!.Name));
        });

        void OpenAlone(EntityUid body)
        {
            var verbs = Em.System<SharedVerbSystem>();
            verbs.ExecuteVerb(verbs.GetLocalVerbs(body, body, typeof(InteractionVerb))
                .Single(verb => verb.Text == Loc.GetString("wg-intimacy-self")), body, body);
        }

        IEnumerable<Button> Unblocks() => Controls().OfType<Button>().Where(button => button.Name?.StartsWith("Unblock") == true);

        int Headings() => Controls().OfType<Label>().Count(label => label.Text == Loc.GetString("wg-intimacy-blocked-heading"));

        IEnumerable<Control> Controls() => IntimacyTest.Descendants(Ui.WindowRoot);
    });

    [Test]
    public Task ConceptionNeedsTheActionsRoute() => Run(new SceneSetup
    {
        Reproduction = true, PlayerConsent = Reproductive, PartnerConsent = Reproductive,
    }, async () =>
    {
        await Pair.Client.WaitAssertion(() =>
        {
            ProtoId<ReagentPrototype> id = "WGCum";
            Assert.That(Pair.Client.ResolveDependency<IPrototypeManager>().Index(id).LocalizedName,
                Is.EqualTo("organic fluid"), "Without fluid consent the reagent keeps its neutral name.");
        });
        await Pair.Server.WaitPost(() => Sessions.Pleasure(Source)!.Adjust(10000));
        await PartnerSends(IntimacyCommand.Start, Contact);
        await Pair.Server.WaitAssertion(() =>
        {
            Sessions.Handle(Partner, new IntimacyRequest(Panel.Revision, IntimacyCommand.FinishConceive,
                route: ConceptionRoute.Anal));
            Assert.That(Em.HasComponent<PrivatePregnancyComponent>(Target), Is.False);
        });
        await PartnerSends(IntimacyCommand.FinishConceive, route: ConceptionRoute.Vaginal);
        await Pair.Server.WaitAssertion(() =>
            Assert.That(Em.HasComponent<PrivatePregnancyComponent>(Target), Is.True));
    });

    [Test]
    public Task FriendlyGestures() => Run(new SceneSetup(), async () =>
    {
        var manner = Loc.GetString("wg-intimacy-manner-Pat-Slow-Gentle");
        (byte, byte) before = default;
        await Pair.Server.WaitPost(() => before = (ArousalOf(Source), ArousalOf(Target)));
        await Post(new IntimacyRequest(Panel.Revision, IntimacyCommand.Start, "WGHeadpat",
            pace: InteractionPace.Slow, intensity: InteractionIntensity.Gentle));
        await Pair.RunTicksSync(Second * 5);
        await Pair.Client.WaitAssertion(() =>
        {
            Assert.That(LinesWith(manner), Is.EqualTo(1));
            Assert.That(Find<RichTextLabel>("ActionDescription").GetMessage(), Does.Contain(manner));
        });
        // A gesture ends by itself and leaves the session ready for the next action.
        await PartnerSends(IntimacyCommand.Settle);
        await PlayerSends(IntimacyCommand.Start, "WGHighFive");
        await Pair.RunTicksSync(Second * 7);
        await Pair.Client.WaitAssertion(() =>
        {
            Assert.That(Panel.IsOpen, Is.True);
            Assert.That(Find<ContainerButton>("TabFavorites").VisibleInTree, Is.True);
        });
        await Pair.Server.WaitAssertion(() =>
            Assert.That((ArousalOf(Source), ArousalOf(Target)), Is.EqualTo(before)));
    });

    [Test]
    public Task ActionTimeLimit() => Run(new SceneSetup(), async () =>
    {
        // Keep both bodies alive on the unpressurized test grid.
        await Pair.Server.WaitPost(() =>
        {
            foreach (var body in new[] { Source, Target })
            {
                Em.EnsureComponent<BreathingImmunityComponent>(body);
                Em.EnsureComponent<PressureImmunityComponent>(body);
                Em.EnsureComponent<TemperatureImmunityComponent>(body);
            }
        });
        await PartnerSends(IntimacyCommand.Start, "WGEmbrace");
        var started = Panel.Revision;
        await Pair.RunTicksSync(Second * 62);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Em.System<MobStateSystem>().IsAlive(Target), Is.True);
            Assert.That(Em.System<ActionBlockerSystem>().CanConsciouslyPerformAction(Target), Is.True);
            Assert.That(Em.System<GenitalConsentSystem>().TargetConsents(Target), Is.True);
            Assert.That(Sessions.Eligible(Target), Is.True, "Target lost eligibility before timeout.");
            Assert.That(Sessions.Eligible(Source), Is.True, "Source lost eligibility before timeout.");
        });
        Assert.That(Panel.Revision, Is.EqualTo(started));
        await Pair.RunTicksSync(Second * 120);
        Assert.That(Panel.Revision, Is.GreaterThan(started), "Timeout should return both players to idle.");
        await PartnerSends(IntimacyCommand.Start, "WGEmbrace");
    });

    [Test]
    public Task NearbyChat() => Run(new SceneSetup(), async () =>
    {
        var observer = await Pair.Server.AddDummySession("NearbyReader");
        EntityUid viewer = default;
        Task Reads(bool expected, string why = null) => Pair.Server.WaitAssertion(() =>
            Assert.That(Sessions.CanReadNearbyChat(viewer, Source), Is.EqualTo(expected), why));
        try
        {
            await Pair.Server.WaitPost(() =>
            {
                viewer = GenitalConsentTestHelpers.SpawnPresentAdult(Em, Player.Map.GridCoords);
                Pair.Server.PlayerMan.SetAttachedEntity(observer, viewer);
                GenitalConsentTestHelpers.SetSsd(Em, viewer, false);
                GrantConsent(Em, viewer, "WGIntimacy", "WGIntimacyNearbyChat");
            });
            await Reads(false);
            await Pair.Client.WaitAssertion(() => Assert.That(Find<CheckBox>("ShareNearby").Pressed, Is.False));
            await PartnerSends(IntimacyCommand.ShareNearby);
            var stale = Panel.Revision;
            await Reads(false, "Both participants must opt in.");
            await PlayerSends(IntimacyCommand.ShareNearby);
            await Pair.Client.WaitAssertion(() => Assert.That(Find<CheckBox>("ShareNearby").Text,
                Is.EqualTo(Loc.GetString("wg-intimacy-share-active"))));
            await Pair.Server.WaitAssertion(() =>
            {
                bool Sees() => Sessions.CanReadNearbyChat(viewer, Source);
                Assert.That(Sees(), Is.True);
                Assert.That(Sessions.CanReadNearbyChat(Target, Source), Is.False);
                GrantConsent(Em, viewer, "WGIntimacy", "WGIntimacyNearby");
                Assert.That(Sees(), Is.False, "Enabling effects alone does not enable messages.");
                GrantConsent(Em, viewer, "WGIntimacy", "WGIntimacyNearbyChat");
                var transform = Em.System<SharedTransformSystem>();
                var origin = Player.Map.GridCoords;
                transform.SetCoordinates(Source, origin);
                transform.SetCoordinates(Target, origin.Offset(Vector2.UnitX));
                transform.SetCoordinates(viewer, origin.Offset(2f * Vector2.UnitX));
                Assert.That(Sees(), Is.True, "One tile from the second participant is enough.");
                transform.SetCoordinates(viewer, origin.Offset(2.01f * Vector2.UnitX));
                Assert.That(Sees(), Is.False, "Extended interaction reach must not extend chat range.");
                transform.SetCoordinates(viewer, origin);
                transform.SetCoordinates(Target, origin);
            });
            await PlayerSends(IntimacyCommand.Start, "WGEmbrace");
            await Pair.Client.WaitAssertion(() =>
            {
                var normal = Ui.GetUIController<ChatUIController>().History
                    .Last(entry => entry.Msg.MessageColorOverride == Normal).Msg;
                Assert.That(normal.Message, Is.EqualTo(Loc.GetString("wg-intimacy-share-active")));
                Assert.That(normal.WrappedMessage, Does.Not.Contain("[font").And.Not.Contain("[bold]"));
            });
            await PartnerSends(new IntimacyRequest(stale, IntimacyCommand.UnshareNearby));
            await Reads(false);
            await PartnerSends(IntimacyCommand.ShareNearby);
            await Reads(true);
            await PlayerSends(IntimacyCommand.Discreet);
            await Reads(false);
            await Pair.Client.WaitAssertion(() => Assert.That(Find<CheckBox>("ShareNearby").Disabled, Is.True));
            await PlayerSends(IntimacyCommand.Discreet);
            await Reads(false, "Leaving Discreet must not resume sharing.");
            await PlayerSends(IntimacyCommand.Stop);

            // Exercise the receiving client's wire format with a name that looks like markup.
            await Pair.Server.WaitPost(() => Em.EntityNetManager!.SendSystemNetworkMessage(
                new NearbyInteractionLine("wg-intimacy-describe-WGEmbrace", "[bold]Alex", "Sam", false,
                    InteractionIntensity.Gentle), Pair.Player!.Channel));
            await Pair.RunTicksSync(4);
            await Pair.Client.WaitAssertion(() =>
            {
                var gentle = Ui.GetUIController<ChatUIController>().History
                    .Last(entry => entry.Msg.Message == Loc.GetString("wg-intimacy-chat-nearby")).Msg;
                Assert.That(gentle.MessageColorOverride, Is.EqualTo(Gentle));
                Assert.That(gentle.WrappedMessage, Does.StartWith("[font size=10]").And.EndWith("[/font]"));
                Assert.That(gentle.WrappedMessage, Does.Contain(@"\[bold]Alex"));
            });
        }
        finally
        {
            await Pair.Server.RemoveDummySession(observer);
        }
    });
}
