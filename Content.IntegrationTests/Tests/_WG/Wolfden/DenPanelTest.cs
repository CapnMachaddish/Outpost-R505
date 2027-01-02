#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Wolfden.Panel;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Shards;
using Content.Server._WG.PlanetCities;
using Content.Server._WG.PlayerPanel;
using Content.Server._WG.Shards;
using Content.Server._WG.Wolfden;
using Content.Server._WG.Wolfden.Events;
using Content.Server._WG.Wolfden.Homes;
using Content.Server._WG.Wolfden.Panel;
using Content.Server.Administration.Managers;
using Content.Shared._WG.Shards;
using Content.Shared._WG.Wolfden;
using Content.Shared._WG.Wolfden.Homes;
using Content.Shared._WG.Wolfden.Panel;
using Content.Shared.Administration;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.Wolfden;

/// <summary>
/// The Wolfden panel in the game: staff see the zones and the people, what they do is done as the boards do it, nobody does
/// anything without the flags for it, and a zone that is gone is no trouble.
/// </summary>
[TestFixture]
[TestOf(typeof(WGDenPanelSystem))]
public sealed class DenPanelTest
{
    private static async Task Until(TestPair pair, Func<bool> done, string what)
    {
        for (var i = 0; i < 6000; i++)
        {
            if (done())
                return;

            await pair.RunTicksSync(3);
        }

        Assert.Fail($"Waited too long until {what}.");
    }

    private static async Task<(TestPair Pair, WGShard Home, ICommonSession Admin)> Den()
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Connected = true, DummyTicker = true });
        var server = pair.Server;
        var den = server.System<WGDenSystem>();
        var homes = server.System<WGDenHomeSystem>();
        await server.WaitPost(() =>
        {
            var cfg = server.CfgMan;
            cfg.SetCVar(CVars.GameAutoPauseEmpty, false);
            ShardLoadTest.NoLimits(cfg);
            cfg.SetCVar(WGShardCVars.PracticeTrips, 0);
            cfg.SetCVar(WGShardCVars.SliceMs, 50f);
            cfg.SetCVar(WGShardCVars.HalfSize, 48);
            cfg.SetCVar(WGShardCVars.EmptySeconds, 100000f);
            cfg.SetCVar(WGShardCVars.BlinkMinutes, 0f);
            cfg.SetCVar(WGShardCVars.Enabled, true);
            cfg.SetCVar(WGDenCVars.HubNumber, 4711);
            cfg.SetCVar(WGDenCVars.HubForm, "WGHubTentCamp");
            cfg.SetCVar(WGDenCVars.HubFolk, nameof(WGHubFolk.Residents));
            cfg.SetCVar(WGDenCVars.EventMinutes, 0f);
            cfg.SetCVar(WGDenCVars.Enabled, true);
        });
        await Until(pair, () => den.HubMap != null, "the hub stands");
        var admin = server.PlayerMan.Sessions.Single();
        await server.WaitPost(() =>
        {
            Promote(pair, admin);
            var minds = server.System<SharedMindSystem>();
            var body = server.EntMan.SpawnAtPosition("MobHuman", den.ArrivalIn(den.HubMap!.Value)!.Value);
            minds.TransferTo(minds.GetOrCreateMind(admin.UserId), body, ghostCheckOverride: true, createGhost: false);
            Assert.That(homes.Settle(admin.UserId), Is.Not.Null);
        });
        var home = homes.HomeOf(admin.UserId)!;
        await Until(pair, () => home is { State: WGShardState.Awake, Busy: false }, "their home is ready");
        return (pair, home, admin);
    }

    private static void Promote(TestPair pair, ICommonSession admin)
    {
        var admins = pair.Server.ResolveDependency<IAdminManager>();
        if (!admins.IsAdmin(admin))
            admins.PromoteHost(admin);
    }

    private static async Task Return(TestPair pair)
    {
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        await server.WaitPost(() =>
        {
            foreach (var panel in server.System<WGDenPanelSystem>().Panels.ToList())
            {
                panel.Close();
            }

            server.CfgMan.SetCVar(WGDenCVars.Enabled, false);
            foreach (var shard in shards.Shards.ToList())
            {
                shards.Delete(shard);
            }
        });
        await Until(pair, () => shards.Shards.Count == 0, "the zones are deleted");

        // The next test clears the server thing by thing, and a body doesn't take that well.
        await server.WaitPost(() =>
        {
            var bodies = new List<EntityUid>();
            var query = server.EntMan.AllEntityQueryEnumerator<HumanoidAppearanceComponent>();
            while (query.MoveNext(out var body, out _))
            {
                bodies.Add(body);
            }

            bodies.ForEach(body => server.EntMan.DeleteEntity(body));
        });
        await pair.CleanReturnAsync();
    }

    private static WGDenPanelWindow? Window(TestPair pair)
    {
        return pair.Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<WGDenPanelWindow>().SingleOrDefault();
    }

    private static IEnumerable<T> All<T>(Control parent) where T : Control
    {
        return parent.Children.SelectMany(child => (child is T found ? new[] { found } : Array.Empty<T>()).Concat(All<T>(child)));
    }

    [Test]
    public async Task StaffSeeAndChangeZones()
    {
        var (pair, home, admin) = await Den();
        var server = pair.Server;
        var panels = server.System<WGDenPanelSystem>();
        var shards = server.System<WGShardSystem>();
        var homes = server.System<WGDenHomeSystem>();
        var den = server.System<WGDenSystem>();
        WGShard wild = default!;
        await server.WaitPost(() =>
        {
            wild = shards.Create("WGShardWild", 61);
            panels.Open(admin);
            panels.Open(admin);
        });
        await Until(pair, () => wild is { State: WGShardState.Awake, Busy: false }, "the wild zone is there");
        var panel = panels.Panels.Single();
        Assert.That(panel.Zone, Is.EqualTo(den.HubZone!.Id), "it opens on the zone the admin is in");

        async Task<WGDenPanelAnswer> Do(WGDenPanelAction action, WGShard? zone, Action<WGDenPanelWish>? with = null, bool confirmed = true)
        {
            var before = panel.LastAnswer;
            var wish = new WGDenPanelWish(action) { Zone = zone?.Id, Confirmed = confirmed };
            with?.Invoke(wish);
            await server.WaitPost(() => panel.HandleMessage(wish));
            await Until(pair, () => !ReferenceEquals(panel.LastAnswer, before), $"{action} is answered");
            return panel.LastAnswer!;
        }

        // The window on the client has all of it.
        await pair.RunTicksSync(150);
        await pair.Client.WaitAssertion(() =>
        {
            var window = Window(pair);
            Assert.That(window, Is.Not.Null);
            Assert.That(window!.IsOff, Is.False);
            Assert.That(window.Zones.List.Shown, Is.EquivalentTo(new[] { den.HubZone!.Id, home.Id, wild.Id }));
            Assert.That(window.Zones.List.Shown.First(), Is.EqualTo(den.HubZone.Id), "the hub comes first");
            Assert.That(window.Zones.Zone!.Hub, Is.Not.Null);
            var words = All<Label>(window).Select(label => label.Text ?? "");
            Assert.That(words.Where(word => word.Contains("wg-")), Is.Empty, "each word is there");
        });

        // What can't be taken back is refused without a second press, and nothing has changed.
        var unconfirmed = server.ResolveDependency<ILocalizationManager>().GetString("wg-den-panel-unconfirmed");
        foreach (var action in new[] { WGDenPanelAction.Delete, WGDenPanelAction.NewLand, WGDenPanelAction.GiveAway, WGDenPanelAction.Empty, WGDenPanelAction.Rewind, WGDenPanelAction.BuildHub })
        {
            var refused = await Do(action, home, confirmed: false);
            Assert.That((refused.Done, refused.Text), Is.EqualTo((false, unconfirmed)), $"{action} without a yes");
        }

        Assert.That(home.Goal, Is.EqualTo(WGShardGoal.Awake));
        Assert.That(den.Building, Is.Null);

        // A home as its owner would change it.
        WGDenHome Now() => homes.TryGetHome(home, out var now) ? now : throw new InvalidOperationException();
        Assert.That((await Do(WGDenPanelAction.ForOwner, home, wish => (wish.Home, wish.Number) = (WGDenHomeAction.Door, (int) WGDenDoor.Public))).Done, Is.True);
        Assert.That(Now().Door, Is.EqualTo(WGDenDoor.Public));
        Assert.That((await Do(WGDenPanelAction.ForOwner, home, wish => (wish.Home, wish.Text) = (WGDenHomeAction.Rename, "Mine"))).Done, Is.False, "a home of one's own has no name");
        Assert.That((await Do(WGDenPanelAction.ForOwner, home, wish => wish.Home = WGDenHomeAction.Leave)).Done, Is.False, "what its members do isn't for the panel");
        Assert.That((await Do(WGDenPanelAction.ForOwner, home, wish => (wish.Home, wish.Number) = (WGDenHomeAction.Door, 99))).Done, Is.False);
        Assert.That((await Do(WGDenPanelAction.ForOwner, wild, wish => wish.Home = WGDenHomeAction.NewCode)).Done, Is.False, "nobody owns the wilds");
        Assert.That((await Do(WGDenPanelAction.NewLand, home)).Done, Is.True);
        Assert.That(Now().Due, Is.LessThanOrEqualTo(DateTime.UtcNow));

        // A home from when land never renewed has no date. New land can be ordered for it once it does.
        await server.WaitAssertion(() =>
        {
            var hours = server.CfgMan.GetCVar(WGDenCVars.ResetHours);
            server.CfgMan.SetCVar(WGDenCVars.ResetHours, 0f);
            Assert.That((panels.Home(Now()).Due, panels.Home(Now()).CanRenew), Is.EqualTo(((DateTime?) null, false)));
            server.CfgMan.SetCVar(WGDenCVars.ResetHours, hours);
            var never = panels.Home(Now() with { Due = DateTime.MaxValue });
            Assert.That((never.Due, never.CanRenew), Is.EqualTo(((DateTime?) null, true)));
        });

        // To disk and back, and to an older file.
        Assert.That((await Do(WGDenPanelAction.Save, home)).Done, Is.True);
        await Until(pair, () => home is { State: WGShardState.Awake, Busy: false, File: not null }, "it is saved");
        var older = home.File!;
        Assert.That((await Do(WGDenPanelAction.Wake, home)).Done, Is.False, "it is awake");
        Assert.That((await Do(WGDenPanelAction.Sleep, home)).Done, Is.True);
        await Until(pair, () => home is { State: WGShardState.Stored, Busy: false }, "it sleeps");
        Assert.That((await Do(WGDenPanelAction.Jump, home)).Done, Is.False, "nobody goes to a zone on disk");
        async Task Listed(string file)
        {
            await pair.RunTicksSync(30);
            await pair.Client.WaitAssertion(() => Assert.That(Window(pair)!.Zones.Danger.Used, Is.EqualTo(file)));
        }

        Assert.That(home.File, Is.Not.EqualTo(older));
        await server.WaitPost(() => panel.HandleMessage(new WGDenPanelSelectMessage(home.Id)));
        await server.WaitPost(() => panel.HandleMessage(new WGDenPanelFilesRequest(home.Id)));
        await Listed(home.File!);
        Assert.That((await Do(WGDenPanelAction.Rewind, home, wish => wish.Text = "no such file")).Done, Is.False);
        Assert.That((await Do(WGDenPanelAction.Rewind, home, wish => wish.Text = older)).Done, Is.True);
        await Until(pair, () => home is { State: WGShardState.Stored, Busy: false } && home.File == older, "the older file counts");
        // The window hears of it with the next look at the zone, and asks for the files then.
        await pair.RunTicksSync(180);
        await Listed(older);
        Assert.That((await Do(WGDenPanelAction.Wake, home)).Done, Is.True);
        await Until(pair, () => home is { State: WGShardState.Awake, Busy: false }, "it is awake again");

        // There, and everybody back out. Nobody's home is deleted with them in it.
        EntityUid? Map() => server.EntMan.GetComponent<TransformComponent>(admin.AttachedEntity!.Value).MapUid;
        Assert.That((await Do(WGDenPanelAction.Jump, home)).Done, Is.True);
        Assert.That(Map(), Is.EqualTo(home.Map));
        Assert.That((await Do(WGDenPanelAction.Delete, home)).Done, Is.False);
        Assert.That((await Do(WGDenPanelAction.Sleep, home)).Done, Is.False);
        Assert.That((await Do(WGDenPanelAction.Empty, home)).Done, Is.True);
        Assert.That(Map(), Is.EqualTo(den.HubMap));
        Assert.That((await Do(WGDenPanelAction.Empty, den.HubZone)).Done, Is.False);
        Assert.That((await Do(WGDenPanelAction.Delete, den.HubZone)).Done, Is.False, "the hub stays");

        // A zone that goes while it is open.
        await server.WaitPost(() => panel.HandleMessage(new WGDenPanelSelectMessage(wild.Id)));
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() => Assert.That(Window(pair)!.Zones.Zone?.Id, Is.EqualTo(wild.Id)));
        Assert.That((await Do(WGDenPanelAction.Delete, wild)).Done, Is.True);
        Assert.That((await Do(WGDenPanelAction.Save, wild)).Done, Is.False, "it is being deleted");
        await Until(pair, () => wild.State == WGShardState.Gone && panel.Zone == null, "it is gone");
        Assert.That((await Do(WGDenPanelAction.Save, wild)).Done, Is.False);
        await server.WaitPost(() => panel.HandleMessage(new WGDenPanelFilesRequest(wild.Id)));
        await server.WaitPost(() => panel.HandleMessage(new WGDenPanelSelectMessage(Guid.NewGuid())));
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
        {
            var window = Window(pair)!;
            Assert.That(window.Zones.Zone, Is.Null);
            Assert.That(window.Zones.List.Shown, Has.No.Member(wild.Id));
            Assert.That(window.Result, Is.Not.Empty);
        });

        await Return(pair);
    }

    [Test]
    public async Task StaffRunTheHubTheEventsAndThePeople()
    {
        var (pair, home, admin) = await Den();
        var server = pair.Server;
        var panels = server.System<WGDenPanelSystem>();
        var den = server.System<WGDenSystem>();
        var events = server.System<WGDenEventSystem>();
        var homes = server.System<WGDenHomeSystem>();
        await server.WaitPost(() => panels.Open(admin, zone: home.Id));
        var panel = panels.Panels.Single();
        var hub = den.HubZone!;

        async Task<WGDenPanelAnswer> Do(WGDenPanelWish wish)
        {
            var before = panel.LastAnswer;
            wish.Confirmed = true;
            await server.WaitPost(() => panel.HandleMessage(wish));
            await Until(pair, () => !ReferenceEquals(panel.LastAnswer, before), $"{wish.Action} is answered");
            return panel.LastAnswer!;
        }

        // The stone.
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.Stir) { Zone = hub.Id, Text = "a test", Strength = 2 })).Done, Is.True);
        Assert.That(den.Mood, Is.EqualTo(WGDenStoneMood.Awake));
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.Stir) { Zone = hub.Id, Text = "too much", Strength = 1000 })).Done, Is.False);
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.Stir) { Zone = hub.Id, Text = "nonsense", Strength = float.NaN })).Done, Is.False);
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.Calm) { Zone = hub.Id, Text = "a test" })).Done, Is.True);
        Assert.That(den.Causes, Is.Empty);

        // A plan changes nothing, and the window takes its number over.
        await server.WaitPost(() => panel.HandleMessage(new WGDenPanelSelectMessage(hub.Id)));
        var plan = (await Do(new WGDenPanelWish(WGDenPanelAction.PreviewHub) { Zone = hub.Id, Choice = "WGHubDenseCity", Number = 99 })).Plan;
        Assert.That((plan?.Form, plan?.Number), Is.EqualTo(("WGHubDenseCity", 99)));
        Assert.That(den.Building, Is.Null);
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() => Assert.That(Window(pair)!.Zones.Land.Plan.Squares, Is.EqualTo(plan!.Width * plan.Width)));
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.PreviewHub) { Zone = hub.Id, Choice = "NoForm" })).Done, Is.False);
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.BuildHub) { Zone = hub.Id, Choice = "NoForm" })).Done, Is.False);

        // Events: now in one zone, later everywhere.
        var flock = server.ProtoMan.Index<WGDenEventPrototype>("WGDenEventFlock");
        int Things() => server.EntMan.Count<WGDenEventThingComponent>();
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.BeginEvent) { Zone = home.Id, Choice = flock.ID })).Done, Is.False, "nobody is at home");
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.BeginEvent) { Zone = hub.Id, Choice = flock.ID })).Done, Is.True);
        Assert.That(Things(), Is.GreaterThan(0));
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.EndEvents) { Zone = hub.Id })).Done, Is.True);
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.EndEvents) { Zone = hub.Id })).Done, Is.False, "they are over already");
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.BeginEvent) { Choice = flock.ID, Minutes = 60 })).Done, Is.True);
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.BeginEvent) { Choice = "NoEvent" })).Done, Is.False);
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.ForgetEvent) { Who = events.Planned.Single().Id })).Done, Is.True);
        Assert.That(events.Planned, Is.Empty);
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.ForgetEvent) { Who = Guid.NewGuid() })).Done, Is.False);
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.Say) { Text = "Hello." })).Done, Is.True);
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.SetWeather) { Zone = hub.Id, Choice = "WGRainLight", Minutes = 5 })).Done, Is.True);
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.SetWeather) { Zone = hub.Id, Minutes = 5 })).Done, Is.True);

        // People: home, back, and to somebody who isn't there.
        EntityUid? Map() => server.EntMan.GetComponent<TransformComponent>(admin.AttachedEntity!.Value).MapUid;
        var me = admin.UserId.UserId;
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.ToHome) { Who = me })).Done, Is.True);
        Assert.That(Map(), Is.EqualTo(home.Map));
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.ToHub) { Who = me })).Done, Is.True);
        Assert.That(Map(), Is.EqualTo(den.HubMap));
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.ToPlayer) { Who = me, Text = "nobody at all" })).Done, Is.False);
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.MakeHome) { Who = me })).Done, Is.False, "they have one");
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.ToHub) { Who = Guid.NewGuid() })).Done, Is.False);

        // The other pages, on the client, with a word for everything.
        var shelves = server.System<WGDenShopSystem>().Keepers();
        Assert.That(shelves, Is.Not.Empty);
        var keeper = server.EntMan.GetNetEntity(shelves[0].Owner);
        foreach (var page in new[] { WGDenPanelPage.People, WGDenPanelPage.Server })
        {
            await server.WaitPost(() => panels.Open(admin, page));
            await server.WaitPost(() => panel.HandleMessage(new WGDenPanelShelvesMessage(keeper)));
            await pair.RunTicksSync(150);
            await pair.Client.WaitAssertion(() =>
            {
                var window = Window(pair)!;
                Assert.That(window.Page, Is.EqualTo(page));
                if (page == WGDenPanelPage.People)
                {
                    Assert.That(window.People.List.Shown, Is.EquivalentTo(new[] { me }));
                    window.People.Pick(me);
                }
                else
                    Assert.That(window.Server.Keepers, Is.EqualTo(shelves.Count));
                Assert.That(All<Label>(window).Select(label => label.Text ?? "").Where(word => word.Contains("wg-")), Is.Empty, $"{page} has all its words");
            });
        }

        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.FillShelves) { Keeper = keeper })).Done, Is.True);
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.FillShelves) { Keeper = server.EntMan.GetNetEntity(admin.AttachedEntity!.Value) })).Done, Is.False, "they keep no shop");

        // Another hub is built while this one stays.
        Assert.That((await Do(new WGDenPanelWish(WGDenPanelAction.BuildHub) { Zone = hub.Id, Choice = "WGHubTentCamp", Folk = "PlayersOnly", Number = 5 })).Done, Is.True);
        Assert.That(den.Building?.Number, Is.EqualTo(5));
        Assert.That(homes.NameOf(den.NextHubZone!), Is.Not.EqualTo(homes.NameOf(hub)));
        await Until(pair, () => den.HubZone != hub && den.HubMap != null, "the next hub stands");
        await pair.RunTicksSync(150);
        await Return(pair);
    }

    /// <summary>Every action refuses without each of its flags, and without the first the window is gone.</summary>
    [Test]
    public async Task NothingIsDoneWithoutTheFlags()
    {
        var (pair, home, admin) = await Den();
        var server = pair.Server;
        var panels = server.System<WGDenPanelSystem>();
        var verbs = server.System<SharedVerbSystem>();
        var loc = server.ResolveDependency<ILocalizationManager>();
        await server.WaitAssertion(() =>
        {
            var data = server.ResolveDependency<IAdminManager>().GetAdminData(admin)!;
            var all = data.Flags;
            var refused = loc.GetString("wg-den-panel-no-permission");
            bool Offered() => verbs.GetLocalVerbs(admin.AttachedEntity!.Value, admin.AttachedEntity.Value, typeof(Verb)).Any(verb => verb.Text == loc.GetString("wg-den-panel-verb"));
            Assert.That(Offered(), Is.True);
            Assert.Multiple(() =>
            {
                foreach (var action in Enum.GetValues<WGDenPanelAction>())
                {
                    foreach (var flag in Enum.GetValues<AdminFlags>().Where(flag => flag != AdminFlags.None && WGDenPanelPermissions.Required(action).HasFlag(flag)))
                    {
                        data.Flags = all & ~flag;
                        var answer = panels.Run(admin, new WGDenPanelWish(action) { Zone = home.Id, Who = admin.UserId.UserId, Confirmed = true }).GetAwaiter().GetResult();
                        data.Flags = all;
                        Assert.That((answer.Done, answer.Text), Is.EqualTo((false, refused)), $"{action} without {flag}");
                    }
                }
            });

            // Somebody who only has the flag for the panels of the players gets neither the window nor the verb.
            data.Flags = all & ~AdminFlags.Server;
            panels.Open(admin);
            Assert.That(panels.Panels, Is.Empty);
            Assert.That(Offered(), Is.False);
            data.Flags = all;

            // One who loses it while the window is open loses the window with the next thing they send.
            panels.Open(admin);
            var panel = panels.Panels.Single();
            data.Flags = all & ~AdminFlags.Server;
            panel.HandleMessage(new WGDenPanelWish(WGDenPanelAction.Stir) { Text = "a test", Strength = 1 });
            data.Flags = all;
            Assert.That(panels.Panels, Is.Empty);
            Assert.That(server.System<WGDenSystem>().Causes, Is.Empty);
        });
        await Return(pair);
    }

    /// <summary>The Player Panel has a tab about Wolfden where there is one. Without it the window only says so.</summary>
    [Test]
    public async Task ItIsOnlyThereWithWolfden()
    {
        var (pair, home, admin) = await Den();
        var server = pair.Server;
        var panels = server.System<WGDenPanelSystem>();
        var players = server.System<WGPlayerPanelSystem>();
        bool Listed() => players.BuildView(players.Request(admin, admin.UserId)!).Sections.Any(section => section.Id == WGDenPlayerPanelIds.Section);
        await server.WaitAssertion(() =>
        {
            Assert.That(Listed(), Is.True);
            var section = players.Section(WGDenPlayerPanelIds.Section)!;
            var data = (WGDenPlayerPanelData) section.GetData(players.Request(admin, admin.UserId)!, null)!;
            Assert.That(data.Home?.Id, Is.EqualTo(home.Id));
            Assert.That(data.Zone?.Id, Is.EqualTo(server.System<WGDenSystem>().HubZone!.Id));

            bool Run(string action, bool confirmed = true) => players.Run(admin, admin.UserId, null, WGDenPlayerPanelIds.Section, action, confirmed: confirmed).GetAwaiter().GetResult().Done;
            Assert.That(Run(WGDenPlayerPanelIds.NewLand, confirmed: false), Is.False);
            Assert.That(Run(WGDenPlayerPanelIds.NewLand), Is.True);
            Assert.That(Run(WGDenPlayerPanelIds.MakeHome), Is.False, "they have one");
            Assert.That(Run(WGDenPlayerPanelIds.OpenShared), Is.False, "they share none");
            Assert.That(Run(WGDenPlayerPanelIds.OpenHome), Is.True);
            Assert.That(panels.Panels.Single().Zone, Is.EqualTo(home.Id));
        });
        await pair.RunTicksSync(30);
        await pair.Client.WaitAssertion(() => Assert.That(Window(pair)!.Zones.Zone?.Home, Is.Not.Null));

        // Switched off, the open window says so, and nothing can be done in it.
        await server.WaitPost(() => server.CfgMan.SetCVar(WGDenCVars.Enabled, false));
        await pair.RunTicksSync(150);
        await server.WaitAssertion(() =>
        {
            Assert.That(Listed(), Is.False);
            Assert.That(panels.Run(admin, new WGDenPanelWish(WGDenPanelAction.Save) { Zone = home.Id }).GetAwaiter().GetResult().Done, Is.False);
        });
        await pair.Client.WaitAssertion(() => Assert.That(Window(pair)!.IsOff, Is.True));
        await server.WaitPost(() => panels.Panels.Single().Close());
        await pair.RunTicksSync(10);
        await server.WaitPost(() => panels.Open(admin));
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() => Assert.That(Window(pair)!.IsOff, Is.True));
        await Return(pair);
    }

    /// <summary>What the list of zones is narrowed to and sorted by.</summary>
    [Test]
    public void ZonesAreFoundAndInOrder()
    {
        WGDenZoneRow Row(WGDenZoneKind kind, string name, string owner = "", WGDenZoneState state = WGDenZoneState.Awake, int players = 0, int visited = 0)
        {
            return new WGDenZoneRow(Guid.NewGuid(), kind, state, name, owner, false, players, players, false, visited == 0 ? null : DateTime.UnixEpoch.AddDays(visited));
        }

        var zones = new List<WGDenZoneRow>
        {
            Row(WGDenZoneKind.Wild, "Wilds", players: 3),
            Row(WGDenZoneKind.Home, "Willow Bend", "Tamsin", WGDenZoneState.Asleep, visited: 2),
            Row(WGDenZoneKind.Hub, "Hub", players: 1),
            Row(WGDenZoneKind.Home, "Ash Hollow", "Wren", visited: 1),
        };
        string[] Names(WGDenZoneFilter filter, WGDenZoneSort sort, string search = "") => WGDenZonesPage.Order(zones, filter, sort, search).Select(row => row.Name).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(Names(WGDenZoneFilter.All, WGDenZoneSort.Kind), Is.EqualTo(new[] { "Hub", "Ash Hollow", "Willow Bend", "Wilds" }));
            Assert.That(Names(WGDenZoneFilter.All, WGDenZoneSort.People), Is.EqualTo(new[] { "Wilds", "Hub", "Ash Hollow", "Willow Bend" }));
            Assert.That(Names(WGDenZoneFilter.Homes, WGDenZoneSort.Visited), Is.EqualTo(new[] { "Willow Bend", "Ash Hollow" }));
            Assert.That(Names(WGDenZoneFilter.All, WGDenZoneSort.Owner, "w"), Is.EqualTo(new[] { "Willow Bend", "Ash Hollow", "Wilds" }));
            Assert.That(Names(WGDenZoneFilter.Asleep, WGDenZoneSort.Name), Is.EqualTo(new[] { "Willow Bend" }));
            Assert.That(Names(WGDenZoneFilter.All, WGDenZoneSort.Name, zones[2].Id.ToString()[..8]), Is.EqualTo(new[] { "Hub" }));
        });
    }
}
