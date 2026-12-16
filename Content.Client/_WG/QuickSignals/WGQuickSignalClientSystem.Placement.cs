using System.Linq;
using System.Numerics;
using Content.Client._WG.Announcements;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Alerts.Widgets;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Shared._WG.QuickSignals;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.QuickSignals;

public sealed partial class WGQuickSignalClientSystem
{
    [Dependency] private WGAnnouncementChipSystem _announcements = default!;

    /// <summary>Puts the notices where the player wants them, following the HUD as it moves.</summary>
    private void PlaceStack(BoxContainer stack)
    {
        var spot = WGQuickSignalPlacement.Find(
            (WGQuickSignalPlace) _cfg.GetCVar(WGQuickSignalCVars.Place),
            _ui.PopupRoot.Size,
            stack.Size,
            _announcements.StackHeight,
            HandsArea(),
            ChatArea(),
            Box(_ui.ActiveScreen?.GetWidget<AlertsUI>()));

        LayoutContainer.SetGrowHorizontal(stack, spot.Horizontal);
        LayoutContainer.SetGrowVertical(stack, spot.Vertical);
        LayoutContainer.SetMarginLeft(stack, spot.Point.X);
        LayoutContainer.SetMarginRight(stack, spot.Point.X);
        LayoutContainer.SetMarginTop(stack, spot.Point.Y);
        LayoutContainer.SetMarginBottom(stack, spot.Point.Y);
    }

    /// <summary>The bar of hands, belt and bag, and any bag that is open above it.</summary>
    private UIBox2? HandsArea()
    {
        if (_ui.ActiveScreen?.GetWidget<HotbarGui>() is not { } hotbar || Box(hotbar.HandContainer.Parent) is not { } hands)
            return null;

        foreach (var storage in new[] { hotbar.SingleStorageContainer, hotbar.LeftStorageContainer, hotbar.RightStorageContainer })
        {
            if (storage.Children.Any(child => child.Visible) && Box(storage) is { } open)
                hands = new UIBox2(hands.Left, MathF.Min(hands.Top, open.Top), hands.Right, hands.Bottom);
        }

        return hands;
    }

    /// <summary>The chat, out to the edge of the game view where the chat has a pane of its own.</summary>
    private UIBox2? ChatArea()
    {
        if (_ui.ActiveScreen is not InGameScreen screen || Box(screen.ChatBox) is not { } chat)
            return null;

        if (Box(screen.GetWidget<MainViewport>()) is { } view && view.Right < chat.Left)
            chat = new UIBox2(view.Right, chat.Top, chat.Right, chat.Bottom);

        return chat;
    }

    private static UIBox2? Box(Control? control)
    {
        if (control is not { VisibleInTree: true } || control.Size.X <= 0f || control.Size.Y <= 0f)
            return null;

        return UIBox2.FromDimensions(control.GlobalPosition, control.Size);
    }
}
