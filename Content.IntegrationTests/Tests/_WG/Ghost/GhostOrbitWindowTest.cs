#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Client._WG.Ghost;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._WG.Ghost;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Ghost;

/// <summary>
/// The window keeps its view and its folded sections in static fields, which every client in the process shares, so
/// this runs with nothing else. Side by side, one test's switch to the Place view renamed the other's section between
/// two rebuilds and the fold was lost.
/// </summary>
[NonParallelizable]
public sealed class GhostOrbitWindowTest : InteractionTest
{
    /// <summary>A click on a section's header folds it, another opens it again, and a refresh keeps it as it was left.</summary>
    [Test]
    public async Task SectionsFoldAndStayFolded()
    {
        GhostOrbitWindow window = default!;
        var receive = typeof(GhostOrbitWindow).GetMethod("OnTargetsReceived", BindingFlags.Instance | BindingFlags.NonPublic)!;
        List<GhostOrbitTarget> Targets(int followers) => new()
        {
            new GhostOrbitTarget { Entity = Player, Name = "Somebody", Category = GhostOrbitCategory.Alive, Followers = followers },
            new GhostOrbitTarget { Entity = Player, Name = "A ship", Category = GhostOrbitCategory.Ship },
        };

        await Client.WaitPost(() =>
        {
            window = new GhostOrbitWindow();
            window.OpenCentered();
            receive.Invoke(window, new object[] { new GhostOrbitTargetsEvent(Targets(0)) });
        });
        await RunTicks(5);

        (ContainerButton Header, Control Body) Section(int index)
        {
            var root = window.FindControl<BoxContainer>("Sections").GetChild(index);
            return ((ContainerButton) root.GetChild(0), root.GetChild(1));
        }

        await Client.WaitAssertion(() => Assert.That(Section(0).Body.Visible, Is.True));
        await ClickControl(Section(0).Header);
        await RunTicks(2);
        await Client.WaitAssertion(() => Assert.That(Section(0).Body.Visible, Is.False, "A click folds the section."));

        await Client.WaitPost(() => receive.Invoke(window, new object[] { new GhostOrbitTargetsEvent(Targets(1)) }));
        await RunTicks(2);
        await Client.WaitAssertion(() => Assert.That(Section(0).Body.Visible, Is.False, "A refresh leaves it folded."));

        await ClickControl(Section(0).Header);
        await RunTicks(2);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Section(0).Body.Visible, Is.True, "Another click opens it.");
            window.Close();
        });
    }

    /// <summary>
    /// The Faction view puts players and ships under their faction, the unaligned last; the Place view puts everything
    /// under where it is, the sector first; the Status view puts all players under alive, critical, SSD or dead.
    /// </summary>
    [Test]
    public async Task ViewsGroupByFactionAndByPlace()
    {
        GhostOrbitWindow window = default!;
        var receive = typeof(GhostOrbitWindow).GetMethod("OnTargetsReceived", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var targets = new List<GhostOrbitTarget>
        {
            new() { Entity = Player, Name = "Free trader", Category = GhostOrbitCategory.Alive, Place = "Asclepiu", PlaceOrder = 1 },
            new() { Entity = Player, Name = "Marine", Category = GhostOrbitCategory.Alive, Faction = "Trans-Solarian Federation", Place = "Sector" },
            new() { Entity = Player, Name = "Frigate", Category = GhostOrbitCategory.Ship, Faction = "Trans-Solarian Federation", Place = "Sector" },
            new() { Entity = Player, Name = "Fallen marine", Category = GhostOrbitCategory.Dead, Faction = "Trans-Solarian Federation", Place = "Sector" },
        };

        List<string> Titles() => window.FindControl<BoxContainer>("Sections").Children
            .Select(root => ((Label) ((BoxContainer) ((ContainerButton) root.GetChild(0)).GetChild(0)).GetChild(1)).Text ?? string.Empty)
            .ToList();

        await Client.WaitPost(() =>
        {
            window = new GhostOrbitWindow();
            window.OpenCentered();
            window.FindControl<Button>("FactionViewButton").Pressed = true;
            typeof(GhostOrbitWindow).GetMethod("SetView", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, new object[] { GhostOrbitWindow.GhostOrbitView.Faction });
            receive.Invoke(window, new object[] { new GhostOrbitTargetsEvent(targets) });
        });
        await RunTicks(2);

        await Client.WaitAssertion(() =>
        {
            var titles = Titles();
            Assert.That(titles, Has.Count.EqualTo(2), string.Join(", ", titles));
            Assert.That(titles[0], Does.Contain("Trans-Solarian Federation"), "A faction comes before the unaligned.");
            Assert.That(titles[1], Does.Contain("Independent"));

            typeof(GhostOrbitWindow).GetMethod("SetView", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, new object[] { GhostOrbitWindow.GhostOrbitView.Place });
            titles = Titles();
            Assert.That(titles, Has.Count.EqualTo(2), string.Join(", ", titles));
            Assert.That(titles[0], Does.Contain("Sector"), "The sector comes before the worlds.");
            Assert.That(titles[1], Does.Contain("Asclepiu"));

            typeof(GhostOrbitWindow).GetMethod("SetView", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, new object[] { GhostOrbitWindow.GhostOrbitView.Status });
            titles = Titles();
            Assert.That(titles, Has.Count.EqualTo(3), string.Join(", ", titles));
            Assert.That(titles[0], Does.Contain("Alive"), "Every living player is in one section, whatever their faction.");
            Assert.That(titles[1], Does.Contain("Dead"));
            Assert.That(titles[2], Does.Contain("Ships"));

            // Leave the session's view as players start with it.
            typeof(GhostOrbitWindow).GetMethod("SetView", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, new object[] { GhostOrbitWindow.GhostOrbitView.Faction });
            window.Close();
        });
    }
}
