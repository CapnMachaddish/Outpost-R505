using System.Linq;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.Client.UserInterface.Systems.Alerts.Widgets;
using Content.Client.UserInterface.Systems.Ghost.Widgets;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Client.UserInterface.Systems.Inventory.Widgets;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Ghost;

/// <summary>Where the ghost menu and its bar fit on the screen without covering what a ghost has to see or click.</summary>
public static class GhostOrbitRoom
{
    /// <summary>How far the menu stays off what it must not cover.</summary>
    public const float Gap = 6;

    /// <summary>How far it stands off the action buttons beside it.</summary>
    public const float SideGap = 10;

    /// <summary>An overlap this small across is no reason to make way.</summary>
    private const float Touch = 8;

    /// <summary>The width of the dock, and the least the table is any use with.</summary>
    public const float DockWidth = 380;
    private const float LeastWide = 560;

    /// <summary>The menu buttons along the top, or null when there are none on screen.</summary>
    public static UIBox2? TopBar(IUserInterfaceManager ui) => Shown(ui.GetActiveUIWidgetOrNull<GameTopMenuBar>());

    /// <summary>The action buttons: a column on the left, or a row along the top with the chat in a panel of its own.</summary>
    public static UIBox2? Actions(IUserInterfaceManager ui)
    {
        // The container is held to the width of one button, and a row of them runs out of it.
        return Around(ui.GetActiveUIWidgetOrNull<ActionsBar>()?.ActionsContainer.GetButtons().Select(button => Shown(button)));
    }

    /// <summary>The box around all of the boxes there are, or null for none.</summary>
    public static UIBox2? Around(IEnumerable<UIBox2?>? boxes)
    {
        UIBox2? around = null;
        foreach (var known in boxes ?? Enumerable.Empty<UIBox2?>())
        {
            if (known is not { } box)
                continue;

            around = around is { } all
                ? new UIBox2(MathF.Min(all.Left, box.Left), MathF.Min(all.Top, box.Top), MathF.Max(all.Right, box.Right), MathF.Max(all.Bottom, box.Bottom))
                : box;
        }

        return around;
    }

    public static UIBox2? Chat(IUserInterfaceManager ui) => Shown((ui.ActiveScreen as InGameScreen)?.ChatBox);

    /// <summary>Return to Body, Ghost Warp and the buttons beside them, or null when they aren't on screen.</summary>
    public static UIBox2? Buttons(IUserInterfaceManager ui) => Shown(ui.GetActiveUIWidgetOrNull<GhostGui>()?.Children.FirstOrDefault());

    /// <summary>Whether a window of some width at some place across reaches a box.</summary>
    public static bool Meets(UIBox2 box, float left, float width) => box.Left + Touch < left + width && box.Right - Touch > left;

    /// <summary>The status alerts, or null when there are none on screen.</summary>
    public static UIBox2? Alerts(IUserInterfaceManager ui) => Shown(ui.GetActiveUIWidgetOrNull<AlertsUI>());

    /// <summary>What a body has along the bottom, for a ghost that has one: its hands with what is beside them, and its inventory.</summary>
    public static List<UIBox2?> Foot(IUserInterfaceManager ui)
    {
        var hotbar = ui.GetActiveUIWidgetOrNull<HotbarGui>();
        var inventory = ui.GetActiveUIWidgetOrNull<InventoryGui>();
        return new List<UIBox2?>
        {
            Shown(hotbar?.HandContainer) != null ? Shown(hotbar?.HandContainer.Parent) : null,
            Shown(hotbar?.SingleStorageContainer),
            Shown(inventory?.InventoryButton),
            Shown(inventory?.InventoryHotbar),
        };
    }

    /// <summary>
    /// The place across for the dock: right beside the action buttons, however many columns of them there are. Without a
    /// column there it is where one would leave it.
    /// </summary>
    public static float Beside(UIBox2? actions, float left)
    {
        return actions is { } box && box.Height >= box.Width ? box.Right + SideGap : left;
    }

    /// <summary>A width that ends before whatever stands to the right, unless that leaves less than <paramref name="least"/>.</summary>
    public static float Short(IEnumerable<UIBox2?> beside, float left, float width, float least)
    {
        foreach (var known in beside)
        {
            if (known is { } box && box.Left - Gap - left >= least)
                width = MathF.Min(width, box.Left - Gap - left);
        }

        return width;
    }

    /// <summary>
    /// The width for the table: as wide as it wants to be, or up to a chat or top bar on its right. It only covers them when
    /// it would be no use beside them.
    /// </summary>
    public static float Wide(UIBox2? chat, UIBox2? topBar, float left, float width)
    {
        var right = left + width;
        foreach (var beside in new[] { chat, topBar })
        {
            if (beside is { } box && box.Left > left + DockWidth)
                right = MathF.Min(right, box.Left - Gap);
        }

        return MathF.Max(MathF.Min(LeastWide, width), right - left);
    }

    /// <summary>
    /// The top and bottom of the space a window of some width has at some place across: under the top bar, a row of action
    /// buttons and any votes, and over the ghost buttons and the separate bar, each only where the window would reach it.
    /// Votes, the bar and what else is at the foot don't count when they would leave less than <paramref name="least"/>.
    /// </summary>
    public static (float Top, float Bottom) Between(UIBox2? topBar, UIBox2? buttons, float height, float left, float width,
        UIBox2? votes = null, float least = 0f, UIBox2? actions = null, UIBox2? bar = null, IEnumerable<UIBox2?>? foot = null)
    {
        var top = Gap;
        foreach (var above in new[] { topBar, actions is { } slots && slots.Width > slots.Height ? actions : null })
        {
            if (above is { } box && Meets(box, left, width))
                top = MathF.Max(top, box.Bottom + Gap);
        }

        var bottom = buttons is { } row && Meets(row, left, width) ? row.Top - Gap : height - Gap;
        if (bar is { } watching && Meets(watching, left, width) && watching.Top - Gap - top >= least)
            bottom = MathF.Min(bottom, watching.Top - Gap);
        foreach (var known in foot ?? Enumerable.Empty<UIBox2?>())
        {
            if (known is { } box && Meets(box, left, width) && box.Top - Gap - top >= least)
                bottom = MathF.Min(bottom, box.Top - Gap);
        }

        if (votes is { } polls && Meets(polls, left, width) && bottom - polls.Bottom - Gap >= least)
            top = MathF.Max(top, polls.Bottom + Gap);

        return (top, bottom);
    }

    /// <summary>Where a control is, or null when it isn't on screen or has no place there yet.</summary>
    public static UIBox2? Shown(Control? control)
    {
        return control is { VisibleInTree: true } && control.Size is { X: > 0f, Y: > 0f } ? control.GlobalRect : null;
    }
}
