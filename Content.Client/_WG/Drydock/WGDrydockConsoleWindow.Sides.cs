using Content.Shared._WG.Drydock;
using Robust.Client.UserInterface.Controls;
using static Content.Client._WG.CombatConsole.WGInstrumentTheme;

namespace Content.Client._WG.Drydock;

/// <summary>The side picker under each hull plating line: the whole ship, or its front, back, left or right.</summary>
public sealed partial class WGDrydockConsoleWindow
{
    private static readonly WGRefitSide?[] SideChoices =
    {
        null, WGRefitSide.Front, WGRefitSide.Back, WGRefitSide.Left, WGRefitSide.Right,
    };

    /// <summary>The side picked for each plating line; a line with none is bought for the whole ship.</summary>
    private readonly Dictionary<string, WGRefitSide> _sides = new();

    private readonly Dictionary<string, (BoxContainer Row, List<(WGRefitSide? Side, Button Button)> Buttons)> _sidePickers = new();

    /// <summary>Builds a line's side keys, hidden until the server says the line is sold by the side.</summary>
    private BoxContainer BuildSidePicker(string id)
    {
        var row = Row();
        row.SeparationOverride = 2;
        row.Visible = false;
        var buttons = new List<(WGRefitSide?, Button)>();
        foreach (var choice in SideChoices)
        {
            var button = new Button { Text = SideName(choice), ToggleMode = true, HorizontalExpand = true };
            button.AddStyleClass("WgCompact");
            button.OnPressed += _ =>
            {
                if (choice is { } side)
                    _sides[id] = side;
                else
                    _sides.Remove(id);
                UpdateRefits(_state, _blocked);
            };
            row.AddChild(button);
            buttons.Add((choice, button));
        }

        _sidePickers[id] = (row, buttons);
        return row;
    }

    /// <summary>The order a line's key sends: the whole line, or the picked side of it.</summary>
    private string SideOrder(string id)
    {
        return _sides.TryGetValue(id, out var side) ? WGRefitSideOrder.Key(id, side) : id;
    }

    /// <summary>
    /// A line as its picked side reads: only the tiers that side has walls for, at that side's prices and bills. Brings
    /// the line's side keys up to date.
    /// </summary>
    private WGDrydockUpgradeEntry Sided(WGDrydockUpgradeEntry entry, bool working)
    {
        if (!_sidePickers.TryGetValue(entry.Id, out var picker))
            return entry;

        var sides = PickedStep(entry)?.Sides;
        picker.Row.Visible = sides is { Count: > 0 } && !working;
        WGRefitSide? picked = _sides.TryGetValue(entry.Id, out var own) ? own : null;
        foreach (var (choice, button) in picker.Buttons)
        {
            button.Pressed = choice == picked;
            button.ToolTip = Loc.GetString("wg-drydock-side-walls", ("count", Walls(sides, choice)));
        }

        // Nothing is sold by the side while a job runs, or once the line is maxed.
        if (picked is not { } side || sides is not { Count: > 0 })
            return entry;

        var steps = new List<WGDrydockRefitStep>();
        foreach (var step in entry.Steps)
        {
            if (step.Sides.Find(s => s.Side == side) is { Walls: > 0 } offer)
                steps.Add(new WGDrydockRefitStep { Tier = step.Tier, Price = offer.Price, Materials = offer.Materials });
        }

        return new WGDrydockUpgradeEntry
        {
            Id = entry.Id,
            Name = entry.Name,
            Mark = entry.Mark,
            Lamp = entry.Lamp,
            Units = entry.Units,
            Tier = entry.Tier,
            MaxTier = entry.MaxTier,
            NextTier = steps.Count > 0 ? steps[0].Tier : 0,
            Steps = steps,
        };
    }

    /// <summary>Walls a side would have replaced, or the whole ship for no side.</summary>
    private static int Walls(List<WGDrydockSideEntry>? sides, WGRefitSide? choice)
    {
        var total = 0;
        foreach (var side in sides ?? new List<WGDrydockSideEntry>())
        {
            if (choice == null || side.Side == choice)
                total += side.Walls;
        }

        return total;
    }
    private static string SideName(WGRefitSide? side)
    {
        return Loc.GetString(side switch
        {
            WGRefitSide.Front => "wg-drydock-side-front",
            WGRefitSide.Back => "wg-drydock-side-back",
            WGRefitSide.Left => "wg-drydock-side-left",
            WGRefitSide.Right => "wg-drydock-side-right",
            _ => "wg-drydock-side-all",
        });
    }
}
