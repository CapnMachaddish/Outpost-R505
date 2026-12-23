#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.Drydock;
using Content.Shared._WG.Drydock;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;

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

    /// <summary>
    /// A tier picked on a line sold by the side is ordered for the picked side too, and only the tiers that side has walls
    /// for are on offer.
    /// </summary>
    [Test]
    public async Task PickedTierHoldsForASide()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        WGDrydockConsoleWindow window = default!;
        WGDrydockTierPips pips = default!;
        Button front = default!, back = default!, buy = default!;
        var orders = new List<(string Refit, int Tier)>();
        await client.WaitPost(() =>
        {
            window = new WGDrydockConsoleWindow();
            window.OnUpgradePressed += (refit, tier) => orders.Add((refit, tier));
            window.UpdateState(SidedState());
            var line = window.FindControl<BoxContainer>("RefitContainer");
            pips = Descendants(line).OfType<WGDrydockTierPips>().Single();
            var buttons = Descendants(line).OfType<Button>().ToList();
            front = buttons.Single(b => b.Text == Loc.GetString("wg-drydock-side-front"));
            back = buttons.Single(b => b.Text == Loc.GetString("wg-drydock-side-back"));
            buy = buttons.Single(b => !b.ToggleMode);
        });

        await client.DoGuiEvent(pips, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Down, default, false,
            new Vector2(10000, 0), new Vector2(10000, 0)));
        await client.WaitAssertion(() =>
        {
            Press(front);
            Assert.That(pips.Selected, Is.EqualTo(3), "Picking a side should keep the picked tier.");
            Press(buy);

            // The back has walls for tier 2 alone.
            Press(back);
            Assert.That(pips.Selected, Is.EqualTo(2), "A side without walls for the picked tier should start on one it has.");
            Press(buy);
        });

        Assert.That(orders, Is.EqualTo(new[]
        {
            (WGRefitSideOrder.Key("Line", WGRefitSide.Front), 3),
            (WGRefitSideOrder.Key("Line", WGRefitSide.Back), 2),
        }));

        await pair.CleanReturnAsync();
    }

    /// <summary>Raises a button's press. The window is never laid out here, so a click would miss it.</summary>
    private static void Press(BaseButton button)
    {
        Assert.That(button.Disabled, Is.False);
        var pressed = (Action<BaseButton.ButtonEventArgs>?) typeof(BaseButton)
            .GetField(nameof(BaseButton.OnPressed), BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(button);
        pressed!.Invoke(new BaseButton.ButtonEventArgs(button,
            new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Up, default, true, default, default)));
    }

    /// <summary>The stock line sold by the side: the front has walls for every tier, the back for tier 2 alone.</summary>
    private static WGDrydockConsoleState SidedState()
    {
        var state = State(1);
        foreach (var step in state.Upgrades[0].Steps)
        {
            step.Sides.Add(new WGDrydockSideEntry { Side = WGRefitSide.Front, Walls = 1, Price = step.Price });
            step.Sides.Add(new WGDrydockSideEntry { Side = WGRefitSide.Back, Walls = step.Tier == 2 ? 1 : 0, Price = step.Price });
        }

        return state;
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
