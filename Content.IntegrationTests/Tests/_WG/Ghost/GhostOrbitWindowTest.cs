#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.Ghost;
using Content.Client.UserInterface.Screens;
using Content.Client.Verbs.UI;
using Content.Client.Voting;
using Content.Client.Voting.UI;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Administration.Managers;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Ghost;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Ghost;

/// <summary>
/// The dock keeps its folded groups in a static field, which every client in the process shares, so this runs with nothing
/// else.
/// </summary>
[NonParallelizable]
public sealed class GhostOrbitWindowTest : InteractionTest
{
    private static readonly NetEntity Ship = new(900001);
    private static readonly NetEntity Captain = new(900002);
    private static readonly NetEntity Doctor = new(900003);
    private static readonly NetEntity Outpost = new(900004);

    /// <summary>
    /// A new list changes the rows there are instead of making new ones, so a tooltip or a press on one survives it, and a
    /// click on a group's header folds it until the next.
    /// </summary>
    [Test]
    public async Task RowsAndFoldsSurviveAnUpdate()
    {
        var window = await OpenWithList(0.1f);
        GhostOrbitRow row = default!;
        await Client.WaitAssertion(() =>
        {
            var section = Hull(window);
            Assert.That(section.Rows.Select(shown => shown.Target.Entity), Is.EqualTo(new[] { Captain, Doctor }), "The owner comes first.");
            row = section.Rows.First();
        });

        await Receive(window, 0.6f);
        await Client.WaitAssertion(() =>
        {
            var section = Hull(window);
            Assert.That(section.Rows.First(), Is.SameAs(row), "An update has to keep the row's control.");
            Assert.That(row.Target.Damage, Is.EqualTo(0.6f), "The kept row has to show the new health.");
            Assert.That(CEntMan.System<GhostOrbitSystem>().JustHurt(Captain), Is.True, "Losing half their health marks somebody as hurt.");
            Assert.That(CEntMan.System<GhostOrbitSystem>().JustHurt(Doctor), Is.False);
        });

        await ClickControl(Hull(window).Header);
        await RunTicks(2);
        await Receive(window, 0.7f);
        await Client.WaitAssertion(() => Assert.That(Hull(window).Open, Is.False, "A click folds the group, and an update leaves it folded."));

        await ClickControl(Hull(window).Header);
        await RunTicks(2);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Hull(window).Open, Is.True, "Another click opens it.");
            window.Close();
        });
    }

    /// <summary>The arrow keys pick rows, and Enter without one takes the best match of the search.</summary>
    [Test]
    public async Task ArrowsPickRows()
    {
        var window = await OpenWithList(0f);
        await Client.WaitAssertion(() =>
        {
            window.List.Move(1);
            Assert.That(window.List.Picked?.Entity, Is.EqualTo(Captain));
            window.List.Move(1);
            Assert.That(window.List.Picked?.Entity, Is.EqualTo(Doctor));
            window.List.Move(1);
            Assert.That(window.List.Picked?.Entity, Is.EqualTo(Doctor), "The last row is the last.");
            window.Close();
        });
    }

    /// <summary>The Wide view lists people only and sorts by its headings, a second time the other way round.</summary>
    [Test]
    public async Task TheTableSorts()
    {
        var window = await OpenWithList(0.5f);
        await Client.WaitAssertion(() =>
        {
            window.SetWide(true);
            window.Render();
            Assert.That(window.Table.Shown.Select(person => person.Entity), Is.EqualTo(new[] { Doctor, Captain }), "By name to begin with, without the ship.");
            window.Table.SortBy(GhostOrbitColumn.Health);
            Assert.That(window.Table.Shown.First().Entity, Is.EqualTo(Captain), "The worst hurt first.");
            window.Table.SortBy(GhostOrbitColumn.Health);
            Assert.That(window.Table.Shown.First().Entity, Is.EqualTo(Doctor), "Again turns it round.");
            window.Close();
        });
    }

    /// <summary>A search counts what it finds in each tab, and a tab shows only its own.</summary>
    [Test]
    public async Task TabsShowTheirOwn()
    {
        var window = await OpenWithList(0f);
        await Client.WaitAssertion(() =>
        {
            CEntMan.System<GhostOrbitSystem>().Model.Filter.SetSearch("vera");
            window.Render();
            Assert.That(window.TabButton(GhostMenuTab.People).Caption, Does.Contain("(2)"), "The captain, and the ship by its owner.");
            Assert.That(window.TabButton(GhostMenuTab.Places).Caption, Does.Contain("(1)"));

            window.SetTab(GhostMenuTab.Places);
            window.Render();
            Assert.That(window.List.Sections.SelectMany(section => section.Rows).Select(row => row.Target.Entity), Is.EqualTo(new[] { Outpost }));
            window.SetTab(GhostMenuTab.People);
            window.Close();
        });
    }

    /// <summary>Enter on a search that only the other tab answers goes to that tab, where Next and Previous go on.</summary>
    [Test]
    public async Task EnterFollowsTheSearchToItsTab()
    {
        var window = await OpenWithList(0f);
        await Client.WaitAssertion(() =>
        {
            var model = CEntMan.System<GhostOrbitSystem>().Model;
            var enter = typeof(GhostOrbitWindow).GetMethod("OnSearchEntered", BindingFlags.Instance | BindingFlags.NonPublic)!;
            model.Filter.SetSearch("ilya");
            enter.Invoke(window, null);
            Assert.That(model.Tab, Is.EqualTo(GhostMenuTab.People));

            model.Filter.SetSearch("vera station");
            enter.Invoke(window, null);
            Assert.That(model.Tab, Is.EqualTo(GhostMenuTab.Places));
            window.SetTab(GhostMenuTab.People);
            window.Close();
        });
    }

    /// <summary>A new order is laid out on the screen, not only kept in the list of rows.</summary>
    [Test]
    public async Task SortedRowsMove()
    {
        var window = await OpenWithList(0.5f);
        await Client.WaitPost(() =>
        {
            window.SetWide(true);
            window.Render();
        });
        await RunTicks(5);
        await Client.WaitPost(() => window.Table.SortBy(GhostOrbitColumn.Health));
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(window.Table.Shown.First().Entity, Is.EqualTo(Captain), "The worst hurt comes first.");
            Assert.That(window.Table.Rows.Select(row => row.GlobalPosition.Y), Is.Ordered.Ascending, "The rows were sorted and stayed where they were.");
            window.Close();
        });
    }

    /// <summary>
    /// With entries side by side there is no wide table, the entries do stand side by side, and a new size keeps the settings
    /// open. Columns of the table that only staff may have stay away from anybody else.
    /// </summary>
    [Test]
    public async Task SizesAndColumns()
    {
        var window = await OpenWithList(0f);
        try
        {
            await Client.WaitAssertion(() =>
            {
                Client.CfgMan.SetCVar(WGGhostMenuCVars.TableColumns, "character,balance,health,job");
                window.SetWide(true);
                window.Render();
                var headings = window.Table.Headings.Select(heading => heading.Column);
                Assert.That(headings, Is.EqualTo(new[] { GhostOrbitColumn.Character, GhostOrbitColumn.Health, GhostOrbitColumn.Job }));
                window.SetWide(false);

                typeof(GhostOrbitWindow).GetMethod("ToggleSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
                Client.CfgMan.SetCVar(WGGhostMenuCVars.TextScale, 1.2f);
                var settings = (Control) typeof(GhostOrbitWindow).GetField("_settings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
                Assert.That(settings.ChildCount, Is.EqualTo(1), "A new text size shut the settings.");

                Client.CfgMan.SetCVar(WGGhostMenuCVars.ListColumns, 2);
                window.SetWide(true);
                window.Render();
                Assert.That(window.List.Visible, Is.True, "The table opened with two columns in the list.");
            });
            await RunTicks(5);
            await Client.WaitAssertion(() =>
            {
                var rows = Hull(window).Rows.ToList();
                Assert.That(rows[1].GlobalPosition.Y, Is.EqualTo(rows[0].GlobalPosition.Y).Within(0.5f));
                Assert.That(rows[1].GlobalPosition.X, Is.GreaterThan(rows[0].GlobalPosition.X));
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(WGGhostMenuCVars.TableColumns, string.Empty);
                Client.CfgMan.SetCVar(WGGhostMenuCVars.TextScale, 1f);
                Client.CfgMan.SetCVar(WGGhostMenuCVars.ListColumns, 1);
                window.Close();
            });
        }
    }

    /// <summary>The Group By row and the drop-downs are on one line each at any text size, until the player pulls the dock to another width.</summary>
    [Test]
    public async Task TheTopRowsFitOnOneLine([Values(1f, 1.4f)] float scale)
    {
        var window = await OpenWithList(0f);
        try
        {
            await Client.WaitPost(() => Client.CfgMan.SetCVar(WGGhostMenuCVars.TextScale, scale));
            await RunTicks(5);
            await Client.WaitAssertion(() =>
            {
                var group = window.GroupRow.Skip(1).ToList();
                Assert.That(group, Has.Count.EqualTo(4));
                Assert.That(group.Select(key => key.GlobalPosition.Y).Distinct().Count(), Is.EqualTo(1), "The Group By row is broken in two.");
                Assert.That(group.Max(key => key.GlobalPosition.X + key.Width), Is.LessThan(window.GlobalPosition.X + window.Width));

                var drops = window.FilterRow.ToList();
                Assert.That(drops, Has.Count.EqualTo(3));
                foreach (var drop in drops)
                {
                    Assert.That(drop.Width, Is.GreaterThanOrEqualTo(drop.MeasureTitle() - 1f), $"{drop.Caption} is cut.");
                }

                Assert.That(drops.Max(drop => drop.GlobalPosition.X + drop.Width), Is.LessThan(window.GlobalPosition.X + window.Width));
                typeof(GhostOrbitWindow).GetField("_pulledWidth", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, 300f);
            });
            await RunTicks(5);
            await Client.WaitPost(() =>
            {
                window.Close();
                window.OpenDocked();
            });
            await RunTicks(5);
            await Client.WaitAssertion(() => Assert.That(window.Width, Is.EqualTo(300f).Within(1f), "The width the player pulled was lost."));
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(WGGhostMenuCVars.TextScale, 1f);
                window.Close();
            });
        }
    }

    /// <summary>A drop-down stays open while entries are ticked, says what is picked, and has no place for statuses among the places.</summary>
    [Test]
    public async Task ADropDownStaysOpen()
    {
        var window = await OpenWithList(0f);
        var filter = CEntMan.System<GhostOrbitSystem>().Model.Filter;
        try
        {
            await Client.WaitAssertion(() =>
            {
                var status = window.DropDown(GhostOrbitFilterKind.Status);
                status.Open();
                Assert.That(status.IsOpen, Is.True);
                Assert.That(status.Options.Select(option => (option.Key, option.Count)), Is.EqualTo(new[] { ("Alive", 2), ("Critical", 0), ("Disconnected", 0), ("Dead", 0) }));

                filter.Toggle(GhostOrbitFilterKind.Status, "Alive");
                filter.Toggle(GhostOrbitFilterKind.Status, "Dead");
                window.Render();
                Assert.That(status.IsOpen, Is.True, "Ticking an entry shut the list.");
                Assert.That(status.Caption, Is.EqualTo("Alive, Dead"));
                Assert.That(status.Options.Count(option => option.Picked), Is.EqualTo(2));

                window.SetTab(GhostMenuTab.Places);
                window.Render();
                Assert.That(status.Visible, Is.False);
                window.Close();
                Assert.That(status.IsOpen, Is.False, "The list outlived the menu.");
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                filter.Clear();
                CEntMan.System<GhostOrbitSystem>().Model.Tab = GhostMenuTab.People;
                window.Close();
            });
        }
    }

    /// <summary>A planet has a button for each layer, or opens into a line for each, by the player's setting. Without its own map there is only space.</summary>
    [Test]
    public async Task PlanetsFollowTheSetting()
    {
        var window = await OpenWithList(0f);
        NetEntity verda = new(900010), neris = new(900011);
        try
        {
            await Client.WaitAssertion(() =>
            {
                var orbit = CEntMan.System<GhostOrbitSystem>();
                var list = new List<GhostOrbitTarget>
                {
                    new() { Entity = verda, Name = "Verda", Category = GhostOrbitCategory.Place, Place = "Sector", Section = "WGGhostPlacesPlanets",
                        Planet = new GhostPlanetPeople { Surface = true, Space = 1, Planetside = 4 } },
                    new() { Entity = neris, Name = "Neris", Category = GhostOrbitCategory.Place, Place = "Sector", Section = "WGGhostPlacesPlanets",
                        Planet = new GhostPlanetPeople { Space = 2 } },
                };
                typeof(GhostOrbitSystem).GetMethod("OnTargets", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(orbit, new object[] { new GhostOrbitTargetsEvent(list) });
                window.SetTab(GhostMenuTab.Places);
                window.Render();
                Assert.That(Row(verda).Layers?.Keys.Select(key => key.Layer), Is.EqualTo(new[] { GhostPlanetLayer.Space, GhostPlanetLayer.Orbit, GhostPlanetLayer.Planetside }));
                Assert.That(Row(verda).Layers?.Keys.Last().Key.Text, Does.Contain("4"));
                Assert.That(Row(neris).Layers?.Keys.Select(key => key.Layer), Is.EqualTo(new[] { GhostPlanetLayer.Space }));

                Client.CfgMan.SetCVar(WGGhostMenuCVars.Planets, (int) GhostMenuPlanets.Lines);
                window.Render();
                Assert.That(Row(verda).Layers, Is.Null);

                var asked = 0;
                void Count() => asked++;
                orbit.OrbitedByHand += Count;
                typeof(GhostOrbitList).GetMethod("Press", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(window.List, new object[] { window.List.Sections.Single(), Row(verda) });
                orbit.OrbitedByHand -= Count;
                Assert.That(asked, Is.Zero, "Opening a planet sent the ghost there.");
                Assert.That(Row(verda).Card?.Layers.Count(), Is.EqualTo(3));
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(WGGhostMenuCVars.Planets, (int) GhostMenuPlanets.Buttons);
                window.SetTab(GhostMenuTab.People);
                window.Close();
            });
        }

        GhostOrbitRow Row(NetEntity planet) => window.List.Sections.SelectMany(section => section.Rows).Single(row => row.Target.Entity == planet);
    }

    /// <summary>With more NPCs than are listed, the heading still has its whole name; the rest is told of on a line of its own while the group is open.</summary>
    [Test]
    public async Task AGroupKeepsItsNameBesideANote()
    {
        const int npcs = GhostOrbitModel.MaxNpcRows + 35;
        var window = await OpenWithList(0f);
        await Client.WaitAssertion(() =>
        {
            var list = Enumerable.Range(0, npcs)
                .Select(i => new GhostOrbitTarget { Entity = new NetEntity(910000 + i), Name = $"Carp {i}", Category = GhostOrbitCategory.Npc }).ToList();
            typeof(GhostOrbitSystem).GetMethod("OnTargets", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(CEntMan.System<GhostOrbitSystem>(), new object[] { new GhostOrbitTargetsEvent(list) { Npcs = npcs, NpcsListed = true } });
            window.Render();
            if (Npcs().Open)
                Fold();
        });
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            Check(false);
            Fold();
        });
        try
        {
            await RunTicks(5);
            await Client.WaitAssertion(() =>
            {
                Check(true);
                Assert.That(Npcs().Rows.Count(), Is.EqualTo(GhostOrbitModel.MaxNpcRows));
            });
        }
        finally
        {
            await Client.WaitPost(Fold);
        }

        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            Check(false);
            window.Close();
        });

        GhostOrbitSection Npcs() => window.List.Sections.Single(section => section.Key == GhostOrbitGroup.Npcs);

        void Fold() => typeof(GhostOrbitList).GetMethod("Fold", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window.List, new object[] { Npcs() });

        void Check(bool open)
        {
            var section = Npcs();
            Assert.That(section.Open, Is.EqualTo(open));
            Assert.That(section.Title.Text, Is.Not.Empty);
            Assert.That(section.Title.Width, Is.GreaterThanOrEqualTo(section.Title.WholeWidth), "The name of the group is cut.");
            Assert.That(section.Note != null, Is.EqualTo(open), "The note is there only while the group is open.");
            if (open)
                Assert.That(section.Note, Does.Contain("35"));
        }
    }

    /// <summary>One button folds every section of a tab, which a new list leaves as it is, and opens them all again. A search is no time for it.</summary>
    [Test]
    public async Task EverySectionFoldsAtOnce()
    {
        var window = await OpenWithList(0f);
        var model = CEntMan.System<GhostOrbitSystem>().Model;
        try
        {
            foreach (var tab in new[] { GhostMenuTab.People, GhostMenuTab.Places })
            {
                await Client.WaitAssertion(() =>
                {
                    window.SetTab(tab);
                    window.Render();
                    window.List.FoldAll();
                    Assert.That(window.List.Sections.Any(section => section.Open), Is.False);
                });
                await Receive(window, 0.2f);
                await Client.WaitAssertion(() =>
                {
                    Assert.That(window.List.AllFolded, Is.True, "An update opened a section.");
                    model.Filter.SetSearch("vera");
                    window.Render();
                    window.List.FoldAll();
                    Assert.That(window.List.Sections.All(section => section.Open), Is.True, "A search has to show what it found.");

                    model.Filter.SetSearch(string.Empty);
                    window.Render();
                    Assert.That(window.List.AllFolded, Is.True, "A search opened the sections for good.");
                    window.List.FoldAll();
                    Assert.That(window.List.Sections.All(section => section.Open), Is.True);
                });
            }
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                model.Filter.SetSearch(string.Empty);
                window.SetTab(GhostMenuTab.People);
                window.Close();
            });
        }
    }

    /// <summary>The context menu of an entry is for active admins.</summary>
    [Test]
    public async Task OnlyAdminsGetAContextMenu()
    {
        var admins = Server.ResolveDependency<IAdminManager>();
        await Server.WaitPost(() =>
        {
            if (admins.IsAdmin(ServerSession))
                admins.DeAdmin(ServerSession);
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            var verbs = UiMan.GetUIController<VerbMenuUIController>();
            Assert.That(CEntMan.System<GhostOrbitSystem>().OpenVerbs(CEntMan.GetNetEntity(CPlayer)), Is.False);
            Assert.That(verbs.OpenMenu is { Visible: true }, Is.False, "Somebody who is no admin got a menu.");
        });

        await Server.WaitPost(() => admins.ReAdmin(ServerSession));
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            var verbs = UiMan.GetUIController<VerbMenuUIController>();
            Assert.That(CEntMan.System<GhostOrbitSystem>().OpenVerbs(Captain), Is.True, "An admin gets a menu for what is out of view too.");
            Assert.That(verbs.OpenMenu?.MenuBody.ChildCount, Is.EqualTo(1), "Nothing says that the server is being asked.");
            verbs.OpenMenu?.Close();
        });
    }

    /// <summary>A ship is on a line under its owner while they are elsewhere, and only then.</summary>
    [Test]
    public async Task AnOwnerAwayHasTheirShipBelow()
    {
        var window = await OpenWithList(0f);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Hull(window).Rows.All(row => row.Ship == null), Is.True, "The owner is aboard.");
            var list = new List<GhostOrbitTarget>
            {
                new() { Entity = Ship, Name = "Marrow Lark", Category = GhostOrbitCategory.Ship, Hull = Ship, OwnerName = "Vera Holt", Owner = Captain, Condition = 0.5f },
                new() { Entity = Captain, Name = "Vera Holt", Category = GhostOrbitCategory.Alive, Damage = 0f },
            };
            typeof(GhostOrbitSystem).GetMethod("OnTargets", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(CEntMan.System<GhostOrbitSystem>(), new object[] { new GhostOrbitTargetsEvent(list) });
            window.Render();
            var captain = window.List.Sections.SelectMany(section => section.Rows).First(row => row.Target.Entity == Captain);
            Assert.That(captain.Ship?.Target.Entity, Is.EqualTo(Ship));
            window.Close();
        });
    }

    /// <summary>Enter on an event that is over goes nowhere, as a click on it does. On one that goes on it orbits.</summary>
    [Test]
    public async Task EnterLeavesAnEndedEventAlone()
    {
        var window = await OpenWithList(0f);
        await Client.WaitAssertion(() =>
        {
            var orbit = CEntMan.System<GhostOrbitSystem>();
            var enter = typeof(GhostOrbitWindow).GetMethod("OnSearchEntered", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var asked = 0;
            void Count() => asked++;
            orbit.OrbitedByHand += Count;
            try
            {
                Send(new GhostOrbitTarget { Entity = Outpost, Name = "Crash", EventKey = "crash:1", Category = GhostOrbitCategory.Interest });
                window.List.Move(1);
                Assert.That(window.List.Picked?.Name, Is.EqualTo("Crash"));
                enter.Invoke(window, null);
                Assert.That(asked, Is.EqualTo(1));

                Send();
                Assert.That(window.List.Picked?.Name, Is.EqualTo("Crash"), "The event the player looks at went with its end.");
                enter.Invoke(window, null);
                Assert.That(asked, Is.EqualTo(1), "The ghost is sent to an event that is over.");
            }
            finally
            {
                orbit.OrbitedByHand -= Count;
                orbit.Hold(null);
                window.Close();
            }

            void Send(params GhostOrbitTarget[] events)
            {
                var list = events.ToList();
                list.Add(new GhostOrbitTarget { Entity = Captain, Name = "Vera Holt", Category = GhostOrbitCategory.Alive });
                typeof(GhostOrbitSystem).GetMethod("OnTargets", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(orbit, new object[] { new GhostOrbitTargetsEvent(list) });
                window.Render();
            }
        });
    }

    /// <summary>In the table, Enter takes somebody it shows and never a ship.</summary>
    [Test]
    public async Task EnterInTheTableTakesAPerson()
    {
        var window = await OpenWithList(0f);
        await Client.WaitAssertion(() =>
        {
            var model = CEntMan.System<GhostOrbitSystem>().Model;
            model.Filter.SetSearch("marrow");
            Assert.That(model.BestMatch(model.Build())?.Entity, Is.EqualTo(Ship));
            window.SetWide(true);
            window.Render();
            var best = model.BestMatch(model.Build(), peopleOnly: true)?.Entity;
            Assert.That(window.Table.Shown.Select(person => (NetEntity?) person.Entity), Does.Contain(best));
            window.Close();
        });
    }

    /// <summary>A new skin leaves a folded menu folded, and a dock pulled wider than the screen ends at its edge.</summary>
    [Test]
    public async Task TheDockKeepsItsState()
    {
        var window = await OpenWithList(0f);
        await Client.WaitAssertion(() =>
        {
            var skin = Client.CfgMan.GetCVar(WolfgateCVars.UiStyle);
            typeof(GhostOrbitWindow).GetMethod("Fold", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, new object[] { true });
            typeof(GhostOrbitWindow).GetMethod("OnSkinChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, new object[] { skin });
            Assert.That(window.Folded, Is.True, "A new skin unfolded the menu.");
            typeof(GhostOrbitWindow).GetMethod("Fold", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, new object[] { false });
            Set("_pulledWidth", UiMan.WindowRoot.Size.X + 200f);
        });
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(window.Position.X + window.Size.X, Is.LessThanOrEqualTo(UiMan.WindowRoot.Size.X + 1f), "The dock runs off the screen.");
            window.Close();
        });

        void Set(string field, object value) => typeof(GhostOrbitWindow).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, value);
    }

    /// <summary>Asked to go back before a warp elsewhere is confirmed, the menu goes back too.</summary>
    [Test]
    public async Task GoingBackBeforeArriving()
    {
        await Client.WaitAssertion(() =>
        {
            var orbit = CEntMan.System<GhostOrbitSystem>();
            Private("Watch", Captain, true);
            orbit.Orbit(Outpost);
            Private("OnArrived", new GhostOrbitArrivedEvent(Outpost));
            Assert.That(Left(), Is.EqualTo(Captain), "The orbit it left is still heard of for a moment.");

            Private("Watch", Captain, true);
            orbit.Orbit(Outpost);
            orbit.Orbit(Captain);
            Private("OnArrived", new GhostOrbitArrivedEvent(Outpost));
            Assert.That(Left(), Is.EqualTo(NetEntity.Invalid), "The orbit it went back to is taken for the one it left.");

            void Private(string name, params object[] args) =>
                typeof(GhostOrbitSystem).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(orbit, args);
            NetEntity Left() => (NetEntity) typeof(GhostOrbitSystem).GetField("_left", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(orbit)!;
        });
    }

    /// <summary>Whatever shoves the dock, as a resized screen or a new skin does, it goes back to its place.</summary>
    [Test]
    public async Task TheDockGoesBackToItsPlace()
    {
        var window = await OpenWithList(0f);
        await RunTicks(5);
        var place = default(Vector2);
        await Client.WaitPost(() =>
        {
            place = window.Position;
            LayoutContainer.SetPosition(window, place + new Vector2(0f, 150f));
        });
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Vector2.Distance(window.Position, place), Is.LessThan(1f), "The dock stayed where it was shoved.");
            window.Close();
        });
    }

    /// <summary>The dock makes way for a vote and comes back after it. One the player put over a vote stays, and the vote goes on top.</summary>
    [Test]
    public async Task AVoteStaysInView()
    {
        var window = await OpenWithList(0f);
        VotePopup vote = default!;
        var before = 0f;
        await Client.WaitAssertion(() =>
        {
            before = window.Position.Y;
            vote = new VotePopup(new VoteManager.ActiveVote(1) { Entries = Array.Empty<VoteManager.VoteEntry>(), EndTime = TimeSpan.FromHours(10) });
            ((DefaultGameScreen) UiMan.ActiveScreen!).VoteMenu.AddChild(vote);
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(window.Position.Y, Is.GreaterThanOrEqualTo(vote.GlobalRect.Bottom), "The dock covers the vote.");
            Assert.That(vote.Parent, Is.Not.EqualTo(UiMan.PopupRoot), "There was room beside the vote.");

            // As if the player had dropped the dock over it.
            Client.CfgMan.SetCVar(WGGhostMenuCVars.DockX, vote.GlobalPosition.X);
            Client.CfgMan.SetCVar(WGGhostMenuCVars.DockY, vote.GlobalPosition.Y);
            window.Close();
            window.OpenDocked();
        });
        try
        {
            await RunTicks(10);
            await Client.WaitAssertion(() =>
            {
                Assert.That(window.GlobalRect.Intersects(vote.GlobalRect), Is.True, "The dock left the place the player gave it.");
                Assert.That(vote.Parent, Is.EqualTo(UiMan.PopupRoot), "The vote is under the dock.");
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(WGGhostMenuCVars.DockX, -1f);
                Client.CfgMan.SetCVar(WGGhostMenuCVars.DockY, -1f);
                window.Close();
            });
        }

        await Client.WaitAssertion(() =>
        {
            Assert.That(vote.Parent, Is.Not.Null.And.Not.EqualTo(UiMan.PopupRoot), "The vote goes back when the menu closes.");
            vote.Orphan();
            window.OpenDocked();
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(window.Position.Y, Is.EqualTo(before).Within(1f), "The dock doesn't come back up after the vote.");
            window.Close();
        });
    }

    /// <summary>The settings behind the gear follow the same settings in the options.</summary>
    [Test]
    public async Task SettingsFollowTheOptions()
    {
        await Client.WaitAssertion(() =>
        {
            var cfg = Client.CfgMan;
            var before = cfg.GetCVar(WGGhostMenuCVars.AfterWarp);
            var settings = new GhostOrbitSettings(new GhostOrbitLook(CEntMan), cfg, () => { });
            try
            {
                UiMan.RootControl.AddChild(settings);
                cfg.SetCVar(WGGhostMenuCVars.AfterWarp, (int) GhostMenuAfterWarp.FoldUp);
                Assert.That(settings.AfterWarp.SelectedId, Is.EqualTo((int) GhostMenuAfterWarp.FoldUp));

                settings.Orphan();
                cfg.SetCVar(WGGhostMenuCVars.AfterWarp, (int) GhostMenuAfterWarp.StayOpen);
                UiMan.RootControl.AddChild(settings);
                Assert.That(settings.AfterWarp.SelectedId, Is.EqualTo((int) GhostMenuAfterWarp.StayOpen), "A change made while the menu was closed is missed.");
            }
            finally
            {
                settings.Orphan();
                cfg.SetCVar(WGGhostMenuCVars.AfterWarp, before);
            }
        });
    }

    /// <summary>
    /// Next on a menu that has been folded up for a while asks for a new list first, and goes by that: whoever was next in
    /// the old one may be gone.
    /// </summary>
    [Test]
    public async Task NextAsksForAFreshList()
    {
        var requests = new ConcurrentQueue<object>();
        void Capture(object? sender, object request) => requests.Enqueue(request);

        await Client.WaitPost(() =>
        {
            Send(Captain, Doctor);
            typeof(GhostOrbitSystem).GetField("_listedAt", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(CEntMan.System<GhostOrbitSystem>(), TimeSpan.FromHours(-1));
        });
        await Server.WaitPost(() => SEntMan.EntityNetManager!.ReceivedSystemMessage += Capture);
        try
        {
            await Client.WaitPost(() => CEntMan.System<GhostOrbitSystem>().Step(1));
            await RunTicks(10);
            Assert.That(requests.OfType<GhostOrbitRequestEvent>(), Is.Not.Empty, "An old list has to be asked for again.");
            Assert.That(requests.OfType<GhostOrbitWarpEvent>(), Is.Empty, "Nobody is orbited by the old list.");

            // The captain is gone from the new one.
            await Client.WaitPost(() => Send(Doctor));
            await RunTicks(10);
            Assert.That(requests.OfType<GhostOrbitWarpEvent>().Select(warp => warp.Target), Is.EqualTo(new[] { Doctor }),
                "The step is taken once the new list is there.");

            // Somebody picked by hand meanwhile is the newer choice.
            requests.Clear();
            await Client.WaitPost(() =>
            {
                var orbit = CEntMan.System<GhostOrbitSystem>();
                typeof(GhostOrbitSystem).GetField("_listedAt", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(orbit, TimeSpan.FromHours(-1));
                orbit.Step(1);
                orbit.Orbit(Captain);
                Send(Doctor);
            });
            await RunTicks(10);
            Assert.That(requests.OfType<GhostOrbitWarpEvent>().Select(warp => warp.Target), Is.EqualTo(new[] { Captain }),
                "The step overruled a newer choice.");
        }
        finally
        {
            await Server.WaitPost(() => SEntMan.EntityNetManager!.ReceivedSystemMessage -= Capture);
        }

        void Send(params NetEntity[] people)
        {
            var list = people.Select(person => new GhostOrbitTarget { Entity = person, Name = $"Person {person}", Category = GhostOrbitCategory.Alive }).ToList();
            typeof(GhostOrbitSystem).GetMethod("OnTargets", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(CEntMan.System<GhostOrbitSystem>(), new object[] { new GhostOrbitTargetsEvent(list) });
        }
    }

    private GhostOrbitSection Hull(GhostOrbitWindow window) => window.List.Sections.Single(section => section.Key == $"hull:{Ship}");

    private async Task<GhostOrbitWindow> OpenWithList(float damage)
    {
        GhostOrbitWindow window = default!;
        await Client.WaitPost(() =>
        {
            window = new GhostOrbitWindow();
            window.OpenDocked();
        });
        await Receive(window, damage);
        await RunTicks(5);
        return window;
    }

    /// <summary>Hands the client a list as if the server had sent it. The player is no ghost, so the server sends none.</summary>
    private async Task Receive(GhostOrbitWindow window, float damage)
    {
        await Client.WaitPost(() =>
        {
            var list = new List<GhostOrbitTarget>
            {
                new() { Entity = Ship, Name = "Marrow Lark", Category = GhostOrbitCategory.Ship, Hull = Ship, OwnerName = "Vera Holt", Owner = Captain },
                new() { Entity = Doctor, Name = "Ilya Ro", Category = GhostOrbitCategory.Alive, Hull = Ship, Damage = 0f },
                new() { Entity = Captain, Name = "Vera Holt", Category = GhostOrbitCategory.Alive, Hull = Ship, Damage = damage },
                new() { Entity = Outpost, Name = "Vera Station", Category = GhostOrbitCategory.Place, Hull = Outpost, Section = "WGGhostPlacesStations" },
            };
            typeof(GhostOrbitSystem).GetMethod("OnTargets", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(CEntMan.System<GhostOrbitSystem>(), new object[] { new GhostOrbitTargetsEvent(list) });
            window.Render();
        });
        await RunTicks(2);
    }
}
