#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Drydock;
using Content.Shared._WG.Drydock;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;

namespace Content.IntegrationTests.Tests._WG.Drydock;

/// <summary>The drydock console window's refit lines.</summary>
[TestFixture]
[TestOf(typeof(WGDrydockConsoleWindow))]
public sealed class WGDrydockConsoleWindowTest
{
    /// <summary>A picked refit tier stays while the same ship is berthed, through a job too, and is dropped for another one.</summary>
    [Test]
    public async Task PickedTierStaysWithItsShip()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        WGDrydockConsoleWindow window = default!;
        WGDrydockTierPips pips = default!;
        await client.WaitPost(() =>
        {
            window = new WGDrydockConsoleWindow();
            window.UpdateState(State(1));
            pips = Descendants(window.FindControl<BoxContainer>("RefitContainer")).OfType<WGDrydockTierPips>().Single();
        });
        Assert.That(pips.Selected, Is.EqualTo(1), "A line should start on its next tier.");

        // A click past the right edge lands on the last lamp.
        await client.DoGuiEvent(pips, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Down, default, false,
            new Vector2(10000, 0), new Vector2(10000, 0)));
        Assert.That(pips.Selected, Is.EqualTo(3), "The last lamp should pick the last tier.");

        await client.WaitPost(() => window.UpdateState(State(1)));
        Assert.That(pips.Selected, Is.EqualTo(3), "The pick should stay while the same ship is berthed.");

        await client.WaitPost(() =>
        {
            window.UpdateState(State(1, working: true));
            window.UpdateState(State(1));
        });
        Assert.That(pips.Selected, Is.EqualTo(3), "The pick should be back once a job on another line ends.");

        await client.WaitPost(() => window.UpdateState(State(2)));
        Assert.That(pips.Selected, Is.EqualTo(1), "Another ship should start on its own next tier.");

        await pair.CleanReturnAsync();
    }

    /// <summary>A console state for a ship with one stock refit line of three tiers, which has no steps while a job runs.</summary>
    private static WGDrydockConsoleState State(int ship, bool working = false)
    {
        return new WGDrydockConsoleState
        {
            Ship = new NetEntity(ship),
            ShipName = "Twin",
            CraneCount = 1,
            Working = working,
            Upgrades = new List<WGDrydockUpgradeEntry>
            {
                new()
                {
                    Id = "Line",
                    Name = "Line",
                    Units = working ? 0 : 1,
                    MaxTier = 3,
                    NextTier = working ? 0 : 1,
                    Steps = Enumerable.Range(1, working ? 0 : 3).Select(tier => new WGDrydockRefitStep { Tier = tier, Price = tier }).ToList(),
                },
            },
        };
    }

    /// <summary>Every control under another, at any depth.</summary>
    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => Descendants(child).Prepend(child));
    }
}
