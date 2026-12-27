#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.Ghost;
using Content.Client.Administration.Managers;
using Content.Server.Administration.Managers;
using Content.Shared._WG.Ghost;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Ghost;

/// <summary>How the ghost menu groups, searches, orders and steps through its list, and what it drops when an admin steps down.</summary>
[TestFixture]
[TestOf(typeof(GhostOrbitModel))]
public sealed class GhostOrbitModelTest
{
    private static readonly MapId Here = new(1);
    private static readonly MapId Elsewhere = new(2);
    private static readonly NetEntity Near = new(1);
    private static readonly NetEntity Far = new(2);
    private static readonly NetEntity Station = new(3);
    private static readonly NetEntity Vera = new(4);
    private static readonly NetEntity Dax = new(5);
    private static readonly NetEntity Kit = new(6);
    private static readonly NetEntity Walker = new(7);

    [Test]
    public async Task GroupsSearchesAndSteps()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            var model = new GhostOrbitModel();
            model.Measure(new MapCoordinates(Vector2.Zero, Here));
            model.Set(List());

            var groups = model.Build();
            Assert.That(groups.Select(group => group.Title).Take(3), Is.EqualTo(new[] { "Marrow Lark", "Dust Runner", "Quiet Outpost" }),
                "What is near comes first, then what is on another map.");
            Assert.That(groups[0].Rows.Select(row => row.Entity), Is.EqualTo(new[] { Vera, Dax }), "The owner comes first.");
            Assert.That(groups[0].OwnerAboard, Is.True);
            Assert.That(groups[1].OwnerAboard, Is.False);
            Assert.That(groups[1].OwnerWhere, Is.EqualTo("Quiet Outpost"), "An owner elsewhere is pointed at, not listed twice.");
            Assert.That(groups.SelectMany(group => group.Rows).Count(row => row.Entity == Kit), Is.EqualTo(1));
            Assert.That(groups.Any(group => group.Rows.Any(row => row.Entity == Walker) && !group.Jump.Valid), Is.True, "Somebody on foot is under their place.");

            // Every word has to match, whichever field it is in.
            model.Filter.SetSearch("tsf crit");
            Assert.That(model.People().Select(person => person.Entity), Is.EqualTo(new[] { Dax }));
            model.Filter.SetSearch("mossy");
            Assert.That(model.BestMatch(model.Build())?.Entity, Is.EqualTo(Kit), "An admin's list is searched by username.");
            model.Filter.SetSearch("vera");
            Assert.That(model.BestMatch(model.Build())?.Entity, Is.EqualTo(Vera), "The person beats the ship that carries their name.");
            model.Filter.SetSearch(string.Empty);

            model.Filter.Statuses.Add(GhostOrbitCategory.Critical);
            Assert.That(model.People().Select(person => person.Entity), Is.EqualTo(new[] { Dax }));
            model.Filter.Clear();

            groups = model.Build();
            Assert.That(model.Step(groups, Vera, 1, GhostMenuNext.ThisGroup), Is.EqualTo(Dax), "Next goes through the group.");
            Assert.That(model.Step(groups, Dax, 1, GhostMenuNext.ThisGroup), Is.EqualTo(Vera), "And round again.");
            Assert.That(model.Step(groups, Near, 1, GhostMenuNext.ThisGroup), Is.EqualTo(Far), "From a ship it goes to the next ship.");
            Assert.That(model.Step(groups, Vera, 1, GhostMenuNext.MostWatched), Is.EqualTo(Kit), "The most watched are a tour of their own.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A faction's people stand by rank and then by name, hurt or not, with its ships after them.</summary>
    [Test]
    public async Task FactionsGoByRank()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            NetEntity sheriff = new(30), zed = new(31), abe = new(32), ship = new(33);
            var list = new List<GhostOrbitTarget>
            {
                new() { Entity = ship, Name = "Aardvark", Category = GhostOrbitCategory.Ship, Hull = ship, Faction = "Alpha League", FactionTag = "AL" },
                new() { Entity = zed, Name = "Zed Poe", Category = GhostOrbitCategory.Alive, Order = -10, Faction = "Alpha League", FactionTag = "AL" },
                new() { Entity = abe, Name = "Abe Lin", Category = GhostOrbitCategory.Alive, Order = -10, Faction = "Alpha League", FactionTag = "AL" },
                new() { Entity = sheriff, Name = "Moe Vance", Category = GhostOrbitCategory.Dead, Order = -70, Faction = "Alpha League", FactionTag = "AL" },
            };
            var model = new GhostOrbitModel { Grouping = GhostMenuGrouping.Faction };
            model.Set(new GhostOrbitTargetsEvent(list));
            var group = model.Build().First(shown => shown.Rows.Any(row => row.Entity == zed));
            Assert.That(group.Rows.Select(row => row.Entity), Is.EqualTo(new[] { sheriff, abe, zed, ship }));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An event the player looks at stays in the list after its end, last and marked as over, until they let go of it.</summary>
    [Test]
    public async Task AHeldEventOutlivesItsEnd()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            var fight = new GhostOrbitTarget { Entity = Vera, Name = "Ship Fight", EventKey = "fight:1", Category = GhostOrbitCategory.Interest };
            var other = new GhostOrbitTarget { Entity = Dax, Name = "Gathering", EventKey = "crowd:1", Category = GhostOrbitCategory.Interest };
            var model = new GhostOrbitModel();
            model.Set(new GhostOrbitTargetsEvent(new List<GhostOrbitTarget> { fight, other }));
            model.Hold(fight);

            var renamed = fight;
            renamed.Name = "Bigger Ship Fight";
            model.Set(new GhostOrbitTargetsEvent(new List<GhostOrbitTarget> { renamed, other }));
            Assert.That(model.HeldIsOver, Is.False, "It only has another name.");

            model.Set(new GhostOrbitTargetsEvent(new List<GhostOrbitTarget> { other }));
            var rows = Events();
            Assert.That(rows.Select(row => row.Name), Is.EqualTo(new[] { "Gathering", "Bigger Ship Fight" }));
            Assert.That(model.IsOver(rows[1]), Is.True);
            Assert.That(model.IsOver(rows[0]), Is.False);

            model.Hold(null);
            Assert.That(Events().Select(row => row.Name), Is.EqualTo(new[] { "Gathering" }), "Let go of, it leaves the list.");

            List<GhostOrbitTarget> Events() => model.Build().Single(group => group.Key == GhostOrbitGroup.Events).Rows;
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A notice the player looks at goes on as the event the server lists for it, and other events about the same thing are
    /// others. A notice sent again after it was over is going on once more.
    /// </summary>
    [Test]
    public async Task AHeldNoticeGoesOnAsItsEvent()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            var warhead = new NetEntity(40);
            var notice = new GhostNoticeEvent { Source = warhead, Title = "Warhead Armed", Text = "It can go off." };
            var boarding = new GhostOrbitTarget { Entity = warhead, Name = "Boarding", EventKey = "boarding:1", Category = GhostOrbitCategory.Interest };
            var listed = new GhostOrbitTarget { Entity = warhead, Name = "Old Bomb", EventKey = $"interest:{warhead}", Category = GhostOrbitCategory.Interest };
            var model = new GhostOrbitModel();
            model.AddNotice(notice);
            model.Hold(Events().Single());

            model.Set(new GhostOrbitTargetsEvent(new List<GhostOrbitTarget> { boarding }) { Notices = new List<GhostNoticeEvent> { notice } });
            Assert.That(Events().Select(row => row.Name), Is.EquivalentTo(new[] { "Boarding", "Warhead Armed" }), "Another event took the notice off the list.");
            Assert.That(model.HeldIsOver, Is.False);

            model.Set(new GhostOrbitTargetsEvent(new List<GhostOrbitTarget> { boarding, listed }) { Notices = new List<GhostNoticeEvent> { notice } });
            Assert.That(model.Held?.EventKey, Is.EqualTo(listed.EventKey));
            Assert.That(model.HeldIsOver, Is.False);
            Assert.That(Events().Select(row => row.Name), Is.EquivalentTo(new[] { "Boarding", "Old Bomb" }));

            // Only the notice is what is searched for, so it stays the one that is looked at.
            model.Hold(null);
            model.Filter.SetSearch("go off");
            model.Hold(Events().Single());
            Assert.That(model.Held?.EventKey, Is.Null, "It went on as an event that the search leaves out.");
            Assert.That(Events().Single().Name, Is.EqualTo("Warhead Armed"));
            model.Filter.SetSearch(string.Empty);

            // Over, and then the same notice again.
            model.Hold(null);
            model.Set(new GhostOrbitTargetsEvent(new List<GhostOrbitTarget>()) { Notices = new List<GhostNoticeEvent> { notice } });
            model.Hold(Events().Single());
            model.Set(new GhostOrbitTargetsEvent(new List<GhostOrbitTarget>()));
            Assert.That(model.HeldIsOver, Is.True);
            model.AddNotice(notice);
            Assert.That(model.HeldIsOver, Is.False, "Sent again, it still counts as over.");
            Assert.That(Events(), Has.Count.EqualTo(1));

            List<GhostOrbitTarget> Events() => model.Build().Single(group => group.Key == GhostOrbitGroup.Events).Rows;
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>What is only an event, such as a ping at an empty spot, can be pinned like anything else.</summary>
    [Test]
    public async Task AnEventCanBePinned()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            NetEntity spot = new(41), gone = new(42);
            var model = new GhostOrbitModel();
            model.Set(new GhostOrbitTargetsEvent(new List<GhostOrbitTarget>
            {
                new() { Entity = spot, Name = "Ghost Ping", EventKey = "ping:1", Category = GhostOrbitCategory.Interest },
                new() { Entity = Vera, Name = "Close Combat", EventKey = "combat:1", Category = GhostOrbitCategory.Interest },
                new() { Entity = Vera, Name = "Vera Holt", Category = GhostOrbitCategory.Alive },
            }));
            model.TogglePin(spot);
            model.TogglePin(gone);
            model.Remember(Vera);

            var groups = model.Build();
            Assert.That(groups.Single(group => group.Key == GhostOrbitGroup.Pinned).Rows.Select(row => row.Name), Is.EqualTo(new[] { "Ghost Ping", "Vera Holt" }),
                "Somebody with a row of their own goes by that one.");
            Assert.That(groups.Single(group => group.Key == GhostOrbitGroup.Events).Rows, Has.Count.EqualTo(2), "The events are as they were.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// This Group is the group of the row that was clicked. Somebody with a live event of their own is toured with their
    /// ship, unless it was the event that was clicked.
    /// </summary>
    [Test]
    public async Task ThisGroupIsWhereTheClickWas()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            var warhead = new NetEntity(8);
            var list = List();
            list.Targets.Insert(0, new GhostOrbitTarget { Entity = Vera, Name = "On the Operating Table", Category = GhostOrbitCategory.Interest });
            list.Targets.Insert(1, new GhostOrbitTarget { Entity = warhead, Name = "Warhead", Category = GhostOrbitCategory.Interest });
            var model = new GhostOrbitModel();
            model.Set(list);
            var groups = model.Build();

            Assert.That(model.Step(groups, Vera, 1, GhostMenuNext.ThisGroup), Is.EqualTo(Dax), "With no click to go by, her ship is her group.");
            Assert.That(model.Step(groups, warhead, 1, GhostMenuNext.ThisGroup), Is.EqualTo(Vera), "What is only an event is toured with the events.");

            model.TourGroup = GhostOrbitGroup.Events;
            Assert.That(model.Step(groups, Vera, 1, GhostMenuNext.ThisGroup), Is.EqualTo(warhead), "Her event was clicked.");
            model.TourGroup = $"hull:{Near}";
            Assert.That(model.Step(groups, Vera, 1, GhostMenuNext.ThisGroup), Is.EqualTo(Dax), "She was clicked aboard her ship.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The Places tab has a section for each kind of place, and the people's tab none. A search looks through both and says
    /// how much each has.
    /// </summary>
    [Test]
    public async Task PlacesHaveATabOfTheirOwn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            NetEntity central = new(20), fortress = new(21), lab = new(22), anchor = new(23), planet = new(24), disk = new(25), bar = new(26);
            var list = List();
            list.Targets.InsertRange(0, new GhostOrbitTarget[]
            {
                new() { Entity = disk, Name = "nuclear authentication disk", Category = GhostOrbitCategory.Object, Section = "WGGhostPlacesObjects" },
                new() { Entity = planet, Name = "Vesta", Category = GhostOrbitCategory.Place, Place = "Sector", Section = "WGGhostPlacesPlanets" },
                new() { Entity = anchor, Name = "Anchor Station", Category = GhostOrbitCategory.Place, Hull = anchor, Section = "WGGhostPlacesAnchors" },
                new() { Entity = lab, Name = "Aster Lab", Category = GhostOrbitCategory.Place, Hull = lab, Faction = "Zeta Union", FactionTag = "ZU", Section = "WGGhostPlacesFactions" },
                new() { Entity = fortress, Name = "Vera Fortress", Category = GhostOrbitCategory.Place, Hull = fortress, Faction = "Alpha League", FactionTag = "AL", Section = "WGGhostPlacesFactions" },
                new() { Entity = central, Name = "Central", Category = GhostOrbitCategory.Place, Hull = central, Section = "WGGhostPlacesCaelestinus" },
                new() { Entity = bar, Name = "The Bar", Category = GhostOrbitCategory.Location, Hull = central },
            });
            var model = new GhostOrbitModel
            {
                Sections = pair.Client.ProtoMan.EnumeratePrototypes<WGGhostPlacesPrototype>().OrderBy(section => section.Order).ToList(),
            };
            model.Set(list);

            Assert.That(model.Build().SelectMany(group => group.Rows).Any(GhostOrbitModel.IsPlace), Is.False, "The people's tab repeats the places.");
            Assert.That(model.Build().Any(group => group.Jump == central), Is.False, "A station with nobody there is a group of its own.");
            Assert.That(model.Build().Single(group => group.Jump == Station).Rows.Single().Entity, Is.EqualTo(Kit), "Whoever is on a station is under it.");

            model.Tab = GhostMenuTab.Places;
            var groups = model.Build();
            var rows = groups.SelectMany(group => group.Rows).ToList();
            Assert.That(rows.Select(row => row.Entity), Is.EqualTo(new[] { central, fortress, lab, anchor, planet, Station, disk }),
                "The sections in order, a faction's places together.");
            Assert.That(model.PeopleAt(rows.Single(row => row.Entity == Station)), Is.EqualTo(1));
            Assert.That(model.PeopleAt(rows.Single(row => row.Entity == planet)), Is.EqualTo(2), "A world counts who is on it.");
            Assert.That(model.PointsOf(rows.Single(row => row.Entity == central)).Single().Entity, Is.EqualTo(bar));
            Assert.That(model.Step(groups, fortress, 1, GhostMenuNext.ThisGroup), Is.EqualTo(lab), "Next stays within the section.");
            Assert.That(model.Step(groups, central, 1, GhostMenuNext.EveryoneAlive), Is.EqualTo(fortress), "And within the tab.");

            model.Filter.SetSearch("vera");
            Assert.That(model.Hits(GhostMenuTab.Places), Is.EqualTo(1));
            Assert.That(model.Hits(GhostMenuTab.People), Is.GreaterThan(0));
            Assert.That(model.BestMatch(model.Build(GhostMenuTab.Places))?.Entity, Is.EqualTo(fortress));
            Assert.That(model.BestMatch(model.Build(GhostMenuTab.People))?.Entity, Is.EqualTo(Vera));
            model.Filter.SetSearch("disk");
            Assert.That(model.Build().Single().Rows.Single().Entity, Is.EqualTo(disk), "The disk can be searched for.");

            // A named spot in a station is no row in the list, so only an admin's search turns it up.
            model.Filter.SetSearch("the bar");
            Assert.That(model.Build(), Is.Empty, "A ghost found what their list doesn't show.");
            Assert.That(model.Hits(GhostMenuTab.Places), Is.Zero);
            list.Admin = true;
            model.Set(list);
            Assert.That(model.Build().Single().Rows.Single().Entity, Is.EqualTo(bar), "An admin can find all.");
            Assert.That(model.Hits(GhostMenuTab.Places), Is.EqualTo(1));

            model.Reset();
            Assert.That(model.Tab, Is.EqualTo(GhostMenuTab.People), "The tab lasts for the round.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The filters go by the status a row shows, Enter never takes what they leave out, and a tab counts the rows it has.</summary>
    [Test]
    public async Task FiltersHoldForEnterAndTheCount()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            NetEntity ship = new(30), drone = new(31), warhead = new(32);
            var list = List();
            list.Targets.AddRange(new GhostOrbitTarget[]
            {
                new() { Entity = ship, Name = "Dax", Category = GhostOrbitCategory.Ship, Hull = ship },
                new() { Entity = new NetEntity(33), Name = "Dax Hurt", Category = GhostOrbitCategory.Critical, Hull = ship },
                new() { Entity = drone, Name = "Drone", Category = GhostOrbitCategory.Xenonid, Disconnected = true },
                new() { Entity = warhead, Name = "Tactical Warhead", Detail = "Warhead, armed", Category = GhostOrbitCategory.Interest },
            });
            var model = new GhostOrbitModel();
            model.Set(list);

            model.Filter.Statuses.Add(GhostOrbitCategory.Disconnected);
            Assert.That(model.People().Select(person => person.Entity), Is.EqualTo(new[] { drone }), "A disconnected xenonid is disconnected.");
            model.Filter.Clear();

            model.Filter.SetSearch("dax");
            Assert.That(model.BestMatch(model.Build())?.Entity, Is.EqualTo(ship), "A ship is found by its own name.");
            model.Filter.Statuses.Add(GhostOrbitCategory.Critical);
            Assert.That(model.BestMatch(model.Build())?.Category, Is.EqualTo(GhostOrbitCategory.Critical), "Enter took a ship the filter leaves out.");
            model.Filter.Clear();

            model.AddNotice(new GhostNoticeEvent { Source = warhead, Title = "Warhead Armed", Text = "A warhead has been armed." });
            model.Filter.SetSearch("armed");
            Assert.That(model.Hits(GhostMenuTab.People), Is.EqualTo(model.Build().Sum(group => group.Rows.Count)), "The tab counts a notice that has no row.");
            Assert.That(model.Hits(GhostMenuTab.People), Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An entry of a drop-down counts the rows it would leave next to the search and the other drop-downs, whatever is picked in its own.</summary>
    [Test]
    public async Task DropDownsCountWhatTheyWouldLeave()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            var list = List();
            list.Targets.Add(new GhostOrbitTarget { Entity = new NetEntity(60), Name = "Some Ghost", Category = GhostOrbitCategory.Ghost, Place = "Sector" });
            var model = new GhostOrbitModel();
            model.Set(list);

            Assert.That(Counts(GhostOrbitFilterKind.Faction), Is.EqualTo(new[] { ("IND", 3), ("TSF", 3) }), "A ghost is of no faction.");
            Assert.That(Counts(GhostOrbitFilterKind.Status), Is.EqualTo(new[] { ("Alive", 3), ("Critical", 1), ("Disconnected", 0), ("Dead", 0) }));
            Assert.That(Counts(GhostOrbitFilterKind.Where), Is.EqualTo(new[] { ("Sector", 5), ("Vesta", 2) }));

            model.Filter.Toggle(GhostOrbitFilterKind.Faction, "TSF");
            Assert.That(Counts(GhostOrbitFilterKind.Faction), Is.EqualTo(new[] { ("IND", 3), ("TSF", 3) }), "Its own picks don't count.");
            Assert.That(Counts(GhostOrbitFilterKind.Status), Is.EqualTo(new[] { ("Alive", 1), ("Critical", 1), ("Disconnected", 0), ("Dead", 0) }));
            Assert.That(Counts(GhostOrbitFilterKind.Where), Is.EqualTo(new[] { ("Sector", 3) }));
            Assert.That(model.Options(GhostOrbitFilterKind.Faction).Single(option => option.Picked).Key, Is.EqualTo("TSF"));

            // What is picked stays, or nobody could let go of it.
            model.Filter.Toggle(GhostOrbitFilterKind.Where, "Vesta");
            Assert.That(Counts(GhostOrbitFilterKind.Faction), Is.EqualTo(new[] { ("IND", 2), ("TSF", 0) }));
            Assert.That(model.People(), Is.Empty);
            model.Filter.Toggle(GhostOrbitFilterKind.Faction, "TSF");
            Assert.That(model.People(), Has.Count.EqualTo(2));

            model.Filter.Clear();
            model.Tab = GhostMenuTab.Places;
            Assert.That(Counts(GhostOrbitFilterKind.Where), Is.EqualTo(new[] { ("Vesta", 1) }));

            (string, int)[] Counts(GhostOrbitFilterKind kind) => model.Options(kind).Select(option => (option.Key, option.Count)).ToArray();
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The four statuses are always in their drop-down, greyed while nobody has them, and picking one leaves those who do.</summary>
    [Test]
    public async Task TheDeadAndTheSsdCanBePicked()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            NetEntity dead = new(80), away = new(81);
            var model = new GhostOrbitModel();
            Assert.That(Status().Select(option => (option.Name, option.Count, option.Dimmed)),
                Is.EqualTo(new[] { ("Alive", 0, true), ("Critical", 0, true), ("SSD", 0, true), ("Dead", 0, true) }));

            var list = List();
            list.Targets.Add(new GhostOrbitTarget { Entity = dead, Name = "Ann Gone", Category = GhostOrbitCategory.Dead, Place = "Sector" });
            list.Targets.Add(new GhostOrbitTarget { Entity = away, Name = "Bo Away", Category = GhostOrbitCategory.Disconnected, Disconnected = true, Place = "Sector" });
            model.Set(list);
            Assert.That(model.People().Select(person => person.Entity), Is.SupersetOf(new[] { dead, away }), "They are left out of the list.");
            foreach (var (key, name, who) in new[] { ("Dead", "Dead", dead), ("Disconnected", "SSD", away) })
            {
                var option = Status().Single(entry => entry.Key == key);
                Assert.That((option.Name, option.Count, option.Dimmed), Is.EqualTo((name, 1, false)));
                model.Filter.Toggle(GhostOrbitFilterKind.Status, key);
                Assert.That(model.People().Select(person => person.Entity), Is.EqualTo(new[] { who }));
                Assert.That(model.Build().SelectMany(group => group.Rows).Select(row => row.Entity), Is.EqualTo(new[] { who }));
                model.Filter.Clear();
            }

            model.Tab = GhostMenuTab.Places;
            Assert.That(Status(), Is.Empty, "Places have no status.");

            List<GhostOrbitOption> Status() => model.Options(GhostOrbitFilterKind.Status);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>People stand under their player company, a ship under its owner's, and the rest under none at the end.</summary>
    [Test]
    public async Task CompaniesAreGroups()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            NetEntity boss = new(70), hand = new(71), loner = new(72), ship = new(73), stray = new(74);
            var list = new List<GhostOrbitTarget>
            {
                new() { Entity = loner, Name = "Abe Lin", Category = GhostOrbitCategory.Alive },
                new() { Entity = hand, Name = "Zed Poe", Category = GhostOrbitCategory.Alive, Company = "Marrow Freight", CompanyTag = "MRW" },
                new() { Entity = boss, Name = "Moe Vance", Category = GhostOrbitCategory.Dead, Company = "Marrow Freight", CompanyTag = "MRW" },
                new() { Entity = ship, Name = "Aardvark", Category = GhostOrbitCategory.Ship, Hull = ship, Owner = boss, OwnerName = "Moe Vance" },
                new() { Entity = stray, Name = "Stray", Category = GhostOrbitCategory.Ship, Hull = stray, OwnerName = "Zed Poe" },
            };
            var model = new GhostOrbitModel { Grouping = GhostMenuGrouping.Company };
            model.Set(new GhostOrbitTargetsEvent(list));
            var groups = model.Build();
            Assert.That(groups.Select(group => group.Title), Is.EqualTo(new[] { "Marrow Freight", "No Company" }));
            Assert.That(groups[0].Tag, Is.EqualTo("MRW"));
            Assert.That(groups[0].Rows.Select(row => row.Entity), Is.EqualTo(new[] { boss, hand, ship }));
            Assert.That(groups[1].Rows.Select(row => row.Entity), Is.EqualTo(new[] { loner, stray }), "The list doesn't say whose the ship is.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A click on a planet goes where most people are, and to its space when nobody is anywhere or the rest is not for the viewer.</summary>
    [Test]
    public void APlanetLeadsToItsBusiestLayer()
    {
        Assert.That(GhostOrbitModel.Busiest(new GhostPlanetPeople { Surface = true }), Is.EqualTo(GhostPlanetLayer.Space));
        Assert.That(GhostOrbitModel.Busiest(new GhostPlanetPeople { Surface = true, Space = 1, Orbit = 2 }), Is.EqualTo(GhostPlanetLayer.Orbit));
        Assert.That(GhostOrbitModel.Busiest(new GhostPlanetPeople { Surface = true, Space = 3, Orbit = 2, Planetside = 9 }), Is.EqualTo(GhostPlanetLayer.Planetside));
        Assert.That(GhostOrbitModel.Busiest(new GhostPlanetPeople { Surface = true, Space = 2, Planetside = 2 }), Is.EqualTo(GhostPlanetLayer.Space));
        Assert.That(GhostOrbitModel.LayersOf(new GhostPlanetPeople { Space = 3 }), Is.EqualTo(new[] { GhostPlanetLayer.Space }));
    }

    /// <summary>With a search on, Next goes through all it found, ships with nobody aboard and events included.</summary>
    [Test]
    public async Task NextFollowsTheSearch()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            NetEntity one = new(50), two = new(51), fight = new(52), other = new(53);
            var list = List();
            list.Targets.AddRange(new GhostOrbitTarget[]
            {
                new() { Entity = one, Name = "Kestrel A", Category = GhostOrbitCategory.Ship, Hull = one },
                new() { Entity = two, Name = "Kestrel B", Category = GhostOrbitCategory.Ship, Hull = two },
                new() { Entity = fight, Name = "Ship Fight", Detail = "Kestrel A against Dust Runner", Category = GhostOrbitCategory.Interest },
                new() { Entity = other, Name = "Kestrel Moon", Category = GhostOrbitCategory.Alive, Hull = Far },
            });
            var model = new GhostOrbitModel();
            model.Set(list);
            model.Filter.SetSearch("kestrel");

            var groups = model.Build();
            var visited = new List<NetEntity>();
            var at = one;
            do
            {
                visited.Add(at);
                at = model.Step(groups, at, 1, GhostMenuNext.ThisGroup)!.Value;
            } while (at != one && visited.Count < 10);

            Assert.That(visited, Is.EquivalentTo(new[] { one, two, fight, other }), "Dust Runner only heads the list of who is aboard.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>What an ordinary ghost's search finds is always something their list shows without it.</summary>
    [Test]
    public async Task ASearchFindsOnlyWhatTheListShows()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            NetEntity core = new(40), bomb = new(41);
            var list = List();
            list.Targets.Add(new GhostOrbitTarget { Entity = core, Name = "Reality anchor: Quiet Outpost", Category = GhostOrbitCategory.Location, Hull = Station });
            list.Targets.Add(new GhostOrbitTarget { Entity = bomb, Name = "nuclear bomb", Category = GhostOrbitCategory.Object, Hull = Station, Section = "WGGhostPlacesObjects" });
            var model = new GhostOrbitModel
            {
                Sections = pair.Client.ProtoMan.EnumeratePrototypes<WGGhostPlacesPrototype>().OrderBy(section => section.Order).ToList(),
            };
            model.Set(list);

            foreach (var tab in new[] { GhostMenuTab.People, GhostMenuTab.Places })
            {
                model.Filter.SetSearch(string.Empty);
                var shown = Entities(tab);
                foreach (var search in new[] { "reality", "nuclear", "outpost", "tsf", "a", "o" })
                {
                    model.Filter.SetSearch(search);
                    Assert.That(Entities(tab), Is.SubsetOf(shown), $"\"{search}\" finds more in {tab} than the list shows.");
                }
            }

            model.Filter.SetSearch("nuclear");
            Assert.That(Entities(GhostMenuTab.Places), Is.EquivalentTo(new[] { bomb }), "The bomb is one of the objects.");

            HashSet<NetEntity> Entities(GhostMenuTab tab)
            {
                return model.Build(tab).SelectMany(group => group.Rows.Select(row => row.Entity).Append(group.Jump)).Where(entity => entity.Valid).ToHashSet();
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The menu stays under the top bar and over the ghost buttons, where it reaches them.</summary>
    [Test]
    public void TheMenuCoversNoButtons()
    {
        var bar = new UIBox2(10, 10, 690, 80);
        var buttons = new UIBox2(355, 845, 925, 880);
        Assert.That(GhostOrbitRoom.Between(bar, buttons, 960, 74, 348), Is.EqualTo((86f, 839f)));

        // On a wide screen the row of buttons starts past the dock, and the table still reaches it.
        buttons = new UIBox2(675, 965, 1245, 1000);
        Assert.That(GhostOrbitRoom.Between(bar, buttons, 1080, 74, 348), Is.EqualTo((86f, 1074f)));
        Assert.That(GhostOrbitRoom.Between(bar, buttons, 1080, 74, 900), Is.EqualTo((86f, 959f)));
        Assert.That(GhostOrbitRoom.Between(null, null, 1080, 74, 348), Is.EqualTo((6f, 1074f)));

        // It starts under a vote as well, unless that leaves too little or the vote is off to the side.
        buttons = new UIBox2(355, 845, 925, 880);
        var vote = new UIBox2(84, 100, 444, 235);
        Assert.That(GhostOrbitRoom.Between(bar, buttons, 960, 74, 348, vote, 320), Is.EqualTo((241f, 839f)));
        Assert.That(GhostOrbitRoom.Between(bar, buttons, 960, 74, 348, vote, 600), Is.EqualTo((86f, 839f)));
        Assert.That(GhostOrbitRoom.Between(bar, buttons, 960, 500, 348, vote, 320), Is.EqualTo((86f, 839f)));
    }

    /// <summary>With the chat in a panel of its own the action buttons are a row along the top, and the table stops at the chat.</summary>
    [Test]
    public void TheMenuKeepsClearOfActionsBarAndChat()
    {
        // The dock stands off the last column of buttons, however many there are, and ends before the chat.
        var column = new UIBox2(10, 100, 74, 706);
        var topBar = new UIBox2(10, 10, 690, 80);
        Assert.That(GhostOrbitRoom.Between(topBar, null, 960, 74, 348, actions: column), Is.EqualTo((86f, 954f)));
        Assert.That(GhostOrbitRoom.Beside(column, 84), Is.EqualTo(84f), "It moves when the first column appears.");
        Assert.That(GhostOrbitRoom.Beside(new UIBox2(10, 100, 138, 420), 84), Is.EqualTo(148f));
        Assert.That(GhostOrbitRoom.Beside(new UIBox2(10, 100, 202, 420), 84), Is.EqualTo(212f));
        Assert.That(GhostOrbitRoom.Beside(null, 84), Is.EqualTo(84f));
        var chat = new UIBox2(500, 10, 900, 235);
        Assert.That(GhostOrbitRoom.Short(new UIBox2?[] { chat, null }, 148, 400, 280), Is.EqualTo(346f));
        Assert.That(GhostOrbitRoom.Short(new UIBox2?[] { chat }, 230, 400, 280), Is.EqualTo(400f), "Too little is left beside the chat.");

        // An admin's ghost with a body has hands and an inventory along the bottom.
        var foot = new UIBox2?[] { new UIBox2(5, 880, 70, 945), new UIBox2(300, 860, 700, 945), null };
        Assert.That(GhostOrbitRoom.Between(topBar, null, 960, 148, 400, least: 320, foot: foot), Is.EqualTo((86f, 854f)));
        Assert.That(GhostOrbitRoom.Between(topBar, null, 960, 148, 100, least: 320, foot: foot), Is.EqualTo((86f, 954f)));

        // Nine slots in a row, each a box of its own.
        var slots = GhostOrbitRoom.Around(Enumerable.Range(0, 9).Select(i => (UIBox2?) UIBox2.FromDimensions(10 + i * 68, 10, 64, 64)).Append(null));
        Assert.That(slots, Is.EqualTo(new UIBox2(10, 10, 618, 74)));
        Assert.That(GhostOrbitRoom.Around(new UIBox2?[] { null }), Is.Null);
        var panelBar = new UIBox2(757, 10, 1270, 80);
        Assert.That(GhostOrbitRoom.Beside(slots, 84), Is.EqualTo(84f));
        Assert.That(GhostOrbitRoom.Between(panelBar, null, 960, 74, 348, actions: slots), Is.EqualTo((80f, 954f)));

        // The separate bar is kept clear of while enough is left, and not for a sliver.
        var bar = new UIBox2(153, 735, 593, 839);
        Assert.That(GhostOrbitRoom.Between(panelBar, null, 960, 74, 348, least: 320, actions: slots, bar: bar), Is.EqualTo((80f, 729f)));
        Assert.That(GhostOrbitRoom.Between(panelBar, null, 960, 74, 348, least: 700, actions: slots, bar: bar), Is.EqualTo((80f, 954f)));
        Assert.That(GhostOrbitRoom.Between(null, null, 960, 74, 348, bar: new UIBox2(420, 735, 860, 839)), Is.EqualTo((6f, 954f)));

        Assert.That(GhostOrbitRoom.Wide(new UIBox2(805, 10, 1270, 235), topBar, 74, 900), Is.EqualTo(725f));
        Assert.That(GhostOrbitRoom.Wide(new UIBox2(1445, 10, 1910, 235), topBar, 74, 900), Is.EqualTo(900f));
        Assert.That(GhostOrbitRoom.Wide(new UIBox2(500, 10, 900, 235), topBar, 74, 900), Is.EqualTo(560f), "The table has to be of some use.");
    }

    /// <summary>Text that doesn't fit ends in an ellipsis, and text that does is left alone.</summary>
    [Test]
    public void LongTextIsCutWithAnEllipsis()
    {
        Assert.That(GhostOrbitText.Fit("Marrow Lark", 11, _ => 1f), Is.EqualTo("Marrow Lark"));
        Assert.That(GhostOrbitText.Fit("Marrow Lark", 10, _ => 1f), Is.EqualTo("Marrow La…"));
        Assert.That(GhostOrbitText.Fit("Marrow Lark", 8, _ => 1f), Is.EqualTo("Marrow…"), "No space before the ellipsis.");
        Assert.That(GhostOrbitText.Fit("Marrow Lark", 0, _ => 1f), Is.EqualTo("…"));

        // Names that differ at the end keep it.
        Assert.That(GhostOrbitText.Fit("Reality anchor: Gamma", 12, _ => 1f, keepsEnd: true), Is.EqualTo("Rea…r: Gamma"));
        Assert.That(GhostOrbitText.Fit("Reality anchor: Gamma", 21, _ => 1f, keepsEnd: true), Is.EqualTo("Reality anchor: Gamma"));
        Assert.That(GhostOrbitText.Fit("Reality anchor: Gamma", 0, _ => 1f, keepsEnd: true), Is.EqualTo("…"));
    }

    /// <summary>Under the pointer nothing moves: what is there stays put and what is new goes last.</summary>
    [Test]
    public void AFrozenOrderKeepsItsPlaces()
    {
        var shown = new List<string> { "b", "a", "c" };
        Assert.That(GhostOrbitModel.KeepOrder(shown, new List<string> { "a", "d", "b" }, frozen: true), Is.EqualTo(new[] { "b", "a", "d" }));
        Assert.That(GhostOrbitModel.KeepOrder(shown, new List<string> { "a", "d", "b" }, frozen: false), Is.EqualTo(new[] { "a", "d", "b" }));
    }

    /// <summary>Giving up admin powers takes the usernames with them, and a list still on its way is not taken in.</summary>
    [Test]
    public async Task SteppingDownDropsTheAdminList()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var admins = server.ResolveDependency<IAdminManager>();
        var clientAdmins = client.ResolveDependency<IClientAdminManager>();
        var session = pair.Player!;

        await server.WaitPost(() =>
        {
            if (admins.IsAdmin(session, includeDeAdmin: true))
                admins.ReAdmin(session);
            else
                admins.PromoteHost(session);
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            Assert.That(clientAdmins.IsActive(), Is.True, "The client never heard it is an admin.");
            Receive();
            Assert.That(Model().Targets, Is.Not.Empty);
            Model().Filter.Places.Add("Hideout");
        });

        await server.WaitPost(() => admins.DeAdmin(session));
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            Assert.That(Model().Targets, Is.Empty, "The admin's list outlived the powers.");
            Assert.That(Model().Filter.Count, Is.Zero, "A filter by a place only admins know would empty the list.");
            Receive();
            Assert.That(Model().Targets, Is.Empty, "A late admin list was taken in.");
        });

        // What the bar was told of a hidden place has no username in it to go by, and no list came with it.
        await server.WaitPost(() => admins.ReAdmin(session));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var orbit = client.System<GhostOrbitSystem>();
            typeof(GhostOrbitSystem).GetProperty(nameof(GhostOrbitSystem.Watched))!.SetValue(orbit, Station);
            var hidden = new GhostOrbitTarget { Entity = Station, Name = "Hideout", Category = GhostOrbitCategory.Place, AdminOnly = true };
            typeof(GhostOrbitSystem).GetMethod("OnWatch", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(orbit, new object[] { new GhostOrbitWatchEvent(Station, hidden, "Hideout", true) });
            Assert.That(orbit.WatchedTarget?.Name, Is.EqualTo("Hideout"));
        });

        await server.WaitPost(() => admins.DeAdmin(session));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var orbit = client.System<GhostOrbitSystem>();
            Assert.That(orbit.WatchedTarget, Is.Null, "The bar still knows the hidden place.");
            Assert.That(orbit.WatchedHull, Is.Null);
        });

        await pair.CleanReturnAsync();
        return;

        GhostOrbitModel Model() => client.System<GhostOrbitSystem>().Model;

        void Receive()
        {
            var list = List();
            list.Admin = true;
            typeof(GhostOrbitSystem).GetMethod("OnTargets", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(client.System<GhostOrbitSystem>(), new object[] { list });
        }
    }

    private static GhostOrbitTargetsEvent List()
    {
        return new GhostOrbitTargetsEvent(new List<GhostOrbitTarget>
        {
            new() { Entity = Far, Name = "Dust Runner", Category = GhostOrbitCategory.Ship, Hull = Far, Map = Here, Position = new Vector2(900, 0), Place = "Sector", OwnerName = "Kit Moss", Owner = Kit },
            new() { Entity = Near, Name = "Marrow Lark", Category = GhostOrbitCategory.Ship, Hull = Near, Map = Here, Position = new Vector2(20, 0), Place = "Sector", FactionTag = "TSF", OwnerName = "Vera Holt", Owner = Vera },
            new() { Entity = Dax, Name = "Dax Orrin", Category = GhostOrbitCategory.Critical, Hull = Near, Map = Here, Place = "Sector", FactionTag = "TSF", Followers = 1 },
            new() { Entity = Vera, Name = "Vera Holt", Category = GhostOrbitCategory.Alive, Hull = Near, Map = Here, Place = "Sector", FactionTag = "TSF", Followers = 4 },
            new() { Entity = Kit, Name = "Kit Moss", Username = "mossy.kit", Category = GhostOrbitCategory.Alive, Hull = Station, Map = Elsewhere, Place = "Vesta", PlaceOrder = 1, Followers = 2 },
            new() { Entity = Walker, Name = "Bo Tan", Category = GhostOrbitCategory.Alive, Map = Elsewhere, Place = "Vesta", PlaceOrder = 1 },
            new() { Entity = Station, Name = "Quiet Outpost", Category = GhostOrbitCategory.Place, Hull = Station, Map = Elsewhere, Place = "Vesta", PlaceOrder = 1, Section = "WGGhostPlacesStations" },
        });
    }
}
