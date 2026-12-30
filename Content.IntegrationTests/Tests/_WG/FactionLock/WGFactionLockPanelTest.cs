#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Content.Client._WG.AHelpTickets;
using Content.Client._WG.FactionLock;
using Content.Client.UserInterface.Systems.Bwoink;
using Content.IntegrationTests.Pair;
using Content.Server._WG.FactionLock;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared._WG.FactionLock;
using Content.Shared.Administration;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Console;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using ServerEui = Content.Server._WG.FactionLock.WGFactionLockEui;

namespace Content.IntegrationTests.Tests._WG.FactionLock;

/// <summary>
/// The staff panel for faction locks: it lists characters with and without a lock, changes and clears them for Admins,
/// only shows them to Moderators, and follows changes made elsewhere. The commands complete each argument.
/// </summary>
[TestFixture]
[TestOf(typeof(WGFactionLockSystem))]
public sealed class WGFactionLockPanelTest
{
    [Test]
    public async Task LocksOfAnOfflinePlayerAreShownSetAndCleared()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var locks = server.System<WGFactionLockSystem>();
        var staff = await Promote(pair);
        var user = await AddAccount(pair, "WGLockOffline", "Mara Quill", "Oskar Venn", "Tilda Rusk");
        await server.WaitPost(() => locks.OpenPanel(staff));
        var panel = locks.Panels.Single();
        Assert.That((await State(pair, panel)).User, Is.Null, "It opens without a player.");

        // By the exact name, as Enter in the search sends it.
        await server.WaitPost(() => panel.HandleMessage(new WGFactionLockFindMessage("WGLockOffline")));
        var state = await State(pair, panel);
        Assert.Multiple(() =>
        {
            Assert.That(state.User, Is.EqualTo(user));
            Assert.That(state.Username, Is.EqualTo("WGLockOffline"));
            Assert.That(state.Place, Is.EqualTo(WGFactionLockPlace.Offline));
            Assert.That(state.CanChange, Is.True);
            Assert.That(state.Characters!.Select(character => character.Name), Is.EqualTo(new[] { "Mara Quill", "Oskar Venn", "Tilda Rusk" }));
            Assert.That(state.Characters!.Select(character => character.Faction), Is.All.Null);
            Assert.That(state.Characters![0].Job, Is.EqualTo("Deputy"));
            Assert.That(state.Characters![0].Species, Is.Not.Empty);
        });

        // Set, then change, with what the window showed.
        state = await Set(pair, panel, state, 0, "TSF", "First try");
        Assert.That(state.ResultError, Is.False, state.Result);
        Assert.That(state.Characters![0].Faction, Is.EqualTo("TSF"));
        Assert.That(state.Characters![1].Faction, Is.Null);
        Assert.That(state.Changes[0].Text, Does.Contain(staff.Name).And.Contain("Mara Quill").And.Contain("First try"));
        Assert.That(state.Changes[0].Text, Does.Not.Contain(user.ToString()));
        var stale = state;
        state = await Set(pair, panel, state, 0, "MMC");
        Assert.That(state.Characters![0].Faction, Is.EqualTo("MMC"));
        Assert.That(state.Changes, Has.Count.EqualTo(2));

        // A press on what isn't true any more does nothing.
        var refused = await Set(pair, panel, stale, 0, null);
        Assert.That(refused.ResultError, Is.True);
        Assert.That(refused.Characters![0].Faction, Is.EqualTo("MMC"));
        refused = await Set(pair, panel, state, 0, "Colonial");
        Assert.That(refused.ResultError, Is.True, "Civilian factions lock nobody.");

        // A change made elsewhere, such as by a command, shows by itself.
        await server.WaitPost(() => _ = locks.ChangeLockAsync(null, user, "WGLockOffline", 2, "PDV"));
        state = await State(pair, panel);
        Assert.That(state.Characters![2].Faction, Is.EqualTo("PDV"));

        state = await Set(pair, panel, state, 0, null);
        Assert.That(state.Characters![0].Faction, Is.Null);
        state = await Set(pair, panel, state, 1, "TSF");
        await server.WaitPost(() => panel.HandleMessage(new WGFactionLockClearAllMessage(user, "Merged by mistake")));
        state = await State(pair, panel);
        Assert.That(state.ResultError, Is.False, state.Result);
        Assert.That(state.Characters!.Select(character => character.Faction), Is.All.Null);
        Assert.That(state.Changes.Count(change => change.Text.Contains("Merged by mistake")), Is.EqualTo(2), "One entry for each lock.");

        var stored = await FromDb(pair, db => db.GetCharacterFactionLocksAsync(user.UserId));
        Assert.That(stored.Select(entry => entry.Faction), Is.All.Null, "It is saved.");
        await server.WaitPost(() => panel.Close());
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ModeratorsLookAndAdminsChange()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var locks = server.System<WGFactionLockSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var staff = await Promote(pair);
        var user = await AddAccount(pair, "WGLockRights", "Pell Arden", "Una Birch");
        await server.WaitPost(() => _ = locks.ChangeLockAsync(null, user, "WGLockRights", 0, "USSP"));

        var data = admins.GetAdminData(staff)!;
        var all = data.Flags;
        await server.WaitPost(() =>
        {
            data.Flags = AdminFlags.Moderator;
            locks.OpenPanel(staff, user, "WGLockRights");
        });
        var panel = locks.Panels.Single();
        var state = await State(pair, panel);
        Assert.That(state.CanChange, Is.False);
        Assert.That(state.Characters![0].Faction, Is.EqualTo("USSP"), "Moderators see the locks.");
        state = await Set(pair, panel, state, 0, null);
        Assert.That(state.ResultError, Is.True);
        Assert.That(state.Characters![0].Faction, Is.EqualTo("USSP"), "Moderators can't change them.");
        await server.WaitPost(() => panel.HandleMessage(new WGFactionLockClearAllMessage(user, string.Empty)));
        Assert.That((await State(pair, panel)).Characters![0].Faction, Is.EqualTo("USSP"));

        // The write asks again by itself, for a right that is lost while the press waits.
        WGFactionLockOutcome outcome = default;
        await server.WaitPost(() => outcome = locks.ChangeLockAsync(staff, user, "WGLockRights", 0, null).GetAwaiter().GetResult().Outcome);
        Assert.That(outcome, Is.EqualTo(WGFactionLockOutcome.NoRights));

        await server.WaitPost(() => data.Flags = all);
        state = await Set(pair, panel, await State(pair, panel), 0, "MMC");
        Assert.That(state.Characters![0].Faction, Is.EqualTo("MMC"), "Admins can.");

        // Without any right the state is empty at once, and the panel closes.
        await server.WaitAssertion(() =>
        {
            data.Flags = AdminFlags.Ban;
            Assert.That(((WGFactionLockEuiState) panel.GetNewState()).Characters, Is.Null);
            panel.HandleMessage(new WGFactionLockSelectMessage(user));
            Assert.That(locks.Panels, Is.Empty);
            locks.OpenPanel(staff, user);
            Assert.That(locks.Panels, Is.Empty);
            data.Flags = all;
            locks.OpenPanel(staff, user);
            Assert.That(locks.Panels, Has.Count.EqualTo(1));
            admins.DeAdmin(staff);
        });
        await pair.RunTicksSync(5);
        Assert.That(locks.Panels, Is.Empty, "Losing the rights closes it.");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheWindowShowsTheRightButtons()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var user = new NetUserId(Guid.NewGuid());

        await client.WaitAssertion(() =>
        {
            var window = new WGFactionLockWindow();
            window.OpenCentered();
            var state = new WGFactionLockEuiState
            {
                User = user,
                Username = "WGLockWindow",
                Place = WGFactionLockPlace.Lobby,
                ActiveSlot = 1,
                CanChange = true,
                Characters = new List<WGFactionLockCharacter>
                {
                    new(0, 10, "Mara Quill", "Human", "Deputy", null),
                    new(1, 11, "Oskar Venn", "Human", "Pirate", "USSP"),
                },
            };
            window.UpdateState(state);
            var rows = window.Rows.ToList();
            Assert.Multiple(() =>
            {
                Assert.That(rows, Has.Count.EqualTo(2));
                Assert.That(rows[0].Set.VisibleInTree, Is.True, "A character without a lock can be locked at once.");
                Assert.That(rows[0].Clear.Visible, Is.False);
                Assert.That(rows[1].Set.Visible, Is.False);
                Assert.That(rows[1].Replace.Visible, Is.True);
                Assert.That(rows[1].Replace.Disabled, Is.True, "It has the lock that is picked.");
                Assert.That(rows[1].Clear.VisibleInTree, Is.True);
                Assert.That(window.ClearAll.Disabled, Is.False);
            });
            rows[1].Pick("TSF");
            rows[1].Arm();
            Assert.That(rows[1].Replace.Disabled, Is.False);

            // Another state for the same player leaves the pick alone; a changed lock doesn't.
            window.UpdateState(state);
            Assert.That(rows[1].Replace.Disabled, Is.False);
            state.Characters = new List<WGFactionLockCharacter> { state.Characters![0], state.Characters[1] with { Faction = "PDV" } };
            window.UpdateState(state);
            Assert.That(window.Rows, Is.EqualTo(rows), "The rows stay.");
            Assert.That(rows[1].Replace.Disabled, Is.True);

            state.CanChange = false;
            window.UpdateState(state);
            Assert.That(rows[0].Set.VisibleInTree, Is.False, "Without the right there are no buttons.");
            Assert.That(rows[1].Clear.VisibleInTree, Is.False);
            Assert.That(window.ClearAll.Visible, Is.False);

            // Accounts the server found are offered for the text they were found with.
            var found = new NetUserId(Guid.NewGuid());
            window.SearchFor("WGNobodyOnline");
            window.ShowFound(new WGFactionLockFoundMessage("something else", new List<WGFactionLockAccount> { new(found, "WGOther") }));
            Assert.That(window.Matches, Is.Empty);
            window.ShowFound(new WGFactionLockFoundMessage("WGNobodyOnline", new List<WGFactionLockAccount> { new(found, "WGNobodyOnline") }));
            Assert.That(window.Matches, Is.EqualTo(new[] { found }));
            window.Close();
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheTicketButtonOpensTheTicketsPlayer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var locks = pair.Server.System<WGFactionLockSystem>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        await Promote(pair);
        var user = await AddAccount(pair, "WGLockTicket", "Ines Calder");
        Button? button = null;

        await client.WaitPost(() =>
        {
            var controller = ui.GetUIController<AHelpUIController>();
            controller.EnsureUIHelper();
            controller.Open(user);
            var control = ((WGTicketAHelpUIHandler) controller.UIHelper!).Control!;
            var words = client.ResolveDependency<ILocalizationManager>().GetString("wg-faction-lock-panel-button");
            button = Inside(control).OfType<Button>().SingleOrDefault(found => found.Text == words);
        });
        Assert.That(button, Is.Not.Null, "The ticket window has the button.");
        await pair.RunTicksSync(5);
        await Click(pair, button!);

        await WaitFor(pair, () => locks.Panels.Any(panel => panel.User == user), "the panel to open on the ticket's player");
        var window = await FindWindow(pair, ui);
        await WaitFor(pair, () => window.User == user && window.Rows.Any(), "the window to show the player's character");

        await pair.Server.WaitPost(() => locks.Panels.Single().Close());
        await client.WaitPost(() => ui.GetUIController<AHelpUIController>().UIHelper?.Close());
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CommandsCompleteEachArgument()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var locks = server.System<WGFactionLockSystem>();
        var staff = await Promote(pair);
        var user = await AddAccount(pair, "WGLockTyped", "Mara Quill", "Oskar Venn");
        await server.WaitPost(() => _ = locks.ChangeLockAsync(null, user, "WGLockTyped", 1, "TSF"));

        foreach (var command in new[] { "factionlock", "factionlock_get", "factionlock_reset", "factionlock_set" })
        {
            Assert.That(await Options(command, string.Empty), Does.Contain(staff.Name).And.Not.Contain("WGLockTyped"), $"{command} offers who is online.");
            Assert.That(await Options(command, "wglockty"), Does.Contain("WGLockTyped"), $"{command} finds an account that is offline.");
        }

        foreach (var command in new[] { "factionlock_get", "factionlock_reset", "factionlock_set" })
        {
            var slots = await Complete(command, "WGLockTyped", string.Empty);
            Assert.That(slots.Options.Select(option => option.Value), Is.EqualTo(new[] { "0", "1" }));
            Assert.That(slots.Options[0].Hint, Does.Contain("Mara Quill"));
            Assert.That(slots.Options[1].Hint, Does.Contain("Oskar Venn"));
        }

        var factions = await Options("factionlock_set", "WGLockTyped", "1", string.Empty);
        Assert.That(factions, Is.SupersetOf(new[] { "TSF", "PDV", "MMC", "USSP" }).And.Not.Contain("Colonial"));
        Assert.That(await Options("factionlock_reset", "WGLockTyped", "1", string.Empty), Is.Empty);
        Assert.That(await Options("factionlock", "WGLockTyped", string.Empty), Is.Empty);
        await pair.CleanReturnAsync();

        async Task<List<string>> Options(string command, params string[] args) =>
            (await Complete(command, args)).Options.Select(option => option.Value).ToList();

        async Task<CompletionResult> Complete(string command, params string[] args)
        {
            Task<CompletionResult> task = null!;
            await server.WaitPost(() =>
            {
                var host = server.ResolveDependency<IConsoleHost>();
                task = host.AvailableCommands[command].GetCompletionAsync(host.LocalShell, args, string.Empty, default).AsTask();
            });
            await pair.RunTicksSync(2);
            return await task;
        }
    }

    /// <summary>The panel's state after its work is done.</summary>
    private static async Task<WGFactionLockEuiState> State(TestPair pair, ServerEui panel)
    {
        await pair.RunTicksSync(5);
        WGFactionLockEuiState state = null!;
        await pair.Server.WaitPost(() => state = (WGFactionLockEuiState) panel.GetNewState());
        return state;
    }

    private static async Task<WGFactionLockEuiState> Set(TestPair pair, ServerEui panel, WGFactionLockEuiState shown, int slot, string? faction, string reason = "")
    {
        var character = shown.Characters!.Single(listed => listed.Slot == slot);
        await pair.Server.WaitPost(() => panel.HandleMessage(
            new WGFactionLockSetMessage(shown.User!.Value, slot, character.ProfileId, character.Faction, faction, reason)));
        return await State(pair, panel);
    }

    /// <summary>An account that only the database knows, with these characters from slot 0 on.</summary>
    private static async Task<NetUserId> AddAccount(TestPair pair, string username, params string[] characters)
    {
        var user = new NetUserId(Guid.NewGuid());
        await FromDb(pair, async db =>
        {
            await db.UpdatePlayerRecordAsync(user, username, IPAddress.Loopback, null);
            await db.InitPrefsAsync(user, Profile(characters[0]), default);
            for (var slot = 1; slot < characters.Length; slot++)
                await db.SaveCharacterSlotAsync(user, Profile(characters[slot]), slot);
            return true;
        });
        return user;
    }

    private static HumanoidCharacterProfile Profile(string name) => new HumanoidCharacterProfile()
        .WithName(name)
        .WithJobPriorities(new Dictionary<ProtoId<JobPrototype>, JobPriority> { ["Deputy"] = JobPriority.High });

    private static async Task<T> FromDb<T>(TestPair pair, Func<IServerDbManager, Task<T>> ask)
    {
        Task<T> task = null!;
        await pair.Server.WaitPost(() => task = ask(pair.Server.ResolveDependency<IServerDbManager>()));
        await pair.RunTicksSync(2);
        return await task;
    }

    private static async Task<ICommonSession> Promote(TestPair pair)
    {
        var admins = pair.Server.ResolveDependency<IAdminManager>();
        var session = pair.Server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        await pair.Server.WaitPost(() =>
        {
            if (admins.IsAdmin(session, includeDeAdmin: true))
                admins.ReAdmin(session);
            else
                admins.PromoteHost(session);
        });
        await pair.RunTicksSync(5);
        Assert.That(admins.HasAdminFlag(session, AdminFlags.Admin | AdminFlags.Moderator), Is.True, "Precondition: the player is an admin.");
        return session;
    }

    private static async Task Click(TestPair pair, Control control)
    {
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            var position = control.PixelSize / 2;
            var coordinates = new ScreenCoordinates(control.GlobalPixelPosition + position, control.Window?.Id ?? default);
            await pair.Client.DoGuiEvent(control, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state, coordinates, default,
                position / control.UIScale, position));
            await pair.RunTicksSync(1);
        }
    }

    private static async Task<WGFactionLockWindow> FindWindow(TestPair pair, IUserInterfaceManager ui)
    {
        WGFactionLockWindow? window = null;
        await WaitFor(pair, () => (window = ui.WindowRoot.Children.OfType<WGFactionLockWindow>().FirstOrDefault()) != null, "the window to open");
        return window!;
    }

    private static async Task WaitFor(TestPair pair, Func<bool> condition, string what)
    {
        var met = condition();
        for (var i = 0; i < 300 && !met; i++)
        {
            await pair.RunTicksSync(1);
            met = condition();
        }

        Assert.That(met, $"Timed out waiting for {what}.");
    }

    private static IEnumerable<Control> Inside(Control control)
    {
        foreach (var child in control.Children)
        {
            yield return child;
            foreach (var deeper in Inside(child))
                yield return deeper;
        }
    }
}
