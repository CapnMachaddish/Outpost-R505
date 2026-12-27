#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Ghost;
using Content.Client._WG.GhostHide;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.GhostHide;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.GhostHide;

/// <summary>The short menu on a listed person, the player's own list and the staff panel.</summary>
[TestFixture]
[TestOf(typeof(WGGhostHidePanel))]
public sealed class WGGhostHideWindowsTest
{
    private static PoolSettings Settings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task OnlyPeopleHaveTheShortMenu()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        await pair.Client.WaitAssertion(() =>
        {
            var orbit = pair.Client.System<GhostOrbitSystem>();
            var (person, ghost, ship) = (new NetEntity(9001), new NetEntity(9002), new NetEntity(9003));
            orbit.Model.Set(new GhostOrbitTargetsEvent(new List<GhostOrbitTarget>
            {
                new() { Entity = person, Name = "Vera Holt", Category = GhostOrbitCategory.Dead },
                new() { Entity = ghost, Name = "Vera Holt", Category = GhostOrbitCategory.Ghost },
                new() { Entity = ship, Name = "Marrow Lark", Category = GhostOrbitCategory.Ship, Hull = ship },
            }));
            Assert.Multiple(() =>
            {
                Assert.That(orbit.ShortVerbs(person), Has.Count.EqualTo(2));
                Assert.That(orbit.ShortVerbs(ghost), Has.Count.EqualTo(2));
                Assert.That(orbit.ShortVerbs(ship), Is.Empty);
                Assert.That(orbit.ShortVerbs(new NetEntity(9004)), Is.Empty);
            });
            orbit.Model.Reset();
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The list says which hides staff were asked about, and doesn't ask twice.</summary>
    [Test]
    public async Task TheListShowsWhatWasAsked()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        await pair.Client.WaitAssertion(() =>
        {
            var hides = pair.Client.System<WGGhostHideSystem>();
            var list = new WGGhostHideList(new GhostOrbitLook(pair.Client.EntMan), hides);
            var root = pair.Client.ResolveDependency<IUserInterfaceManager>().RootControl;
            root.AddChild(list);
            Assert.That(list.Asks, Is.Empty);

            typeof(WGGhostHideSystem).GetMethod("OnList", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(hides, new object[]
                {
                    new WGGhostHideListEvent(new List<WGGhostHideEntry>
                    {
                        new(2, "Vera Holt", DateTime.UtcNow, false),
                        new(1, "Tam Oak", DateTime.UtcNow, true),
                    }),
                });
            Assert.Multiple(() =>
            {
                Assert.That(list.Asks.Keys, Is.EquivalentTo(new[] { 1, 2 }));
                Assert.That(list.Asks[2].Disabled, Is.False);
                Assert.That(list.Asks[1].Disabled, Is.True);
            });
            list.Orphan();
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ThePanelSearchesAndOnlyAdminsUndo()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        await pair.Client.WaitAssertion(() =>
        {
            var panel = new WGGhostHidePanel();
            var state = new WGGhostHideEuiState
            {
                Rows = new List<WGGhostHideRow>
                {
                    new(1, "ember", "Vera Holt", "quartz", "Tam Oak", "please", DateTime.UtcNow, DateTime.UtcNow),
                    new(2, "basalt", "Ines Vale", "quartz", "Tam Oak", string.Empty, DateTime.UtcNow, null),
                },
                Search = "quartz",
                CanUndo = true,
            };
            panel.SetState(state);
            Assert.That(panel.Search.Text, Is.EqualTo("quartz"));
            Assert.That(panel.Buttons.Keys, Is.EqualTo(new[] { 1, 2 }), "Requests don't come first.");
            Assert.That(panel.Buttons.Values.Any(button => button.Disabled), Is.False);

            panel.Search.SetText("quartz ember", invokeEvent: true);
            Assert.That(panel.Buttons.Keys, Is.EqualTo(new[] { 1 }));

            // A later answer leaves the search alone.
            state.CanUndo = false;
            panel.SetState(state);
            Assert.That(panel.Search.Text, Is.EqualTo("quartz ember"));
            Assert.That(panel.Buttons[1].Disabled, Is.True, "Somebody who may only read can undo.");
            panel.Close();
        });
        await pair.CleanReturnAsync();
    }
}
