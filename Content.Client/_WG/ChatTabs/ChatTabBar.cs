using System.Numerics;
using Content.Client._WG.UserInterface.WindowPopout;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._WG.ChatTabs;

/// <summary>
/// The row of chat tabs above a chat log: click a tab to select it, right-click it to edit it.
/// </summary>
public sealed class ChatTabBar : BoxContainer
{
    public const string StyleClassChatTab = "wgChatTab";

    private readonly ChatTabsUIController _tabs;
    private readonly BoxContainer _buttons;
    private readonly ChatTabStrip _strip;
    private readonly Button _addButton;
    private readonly ChatTabChevron _collapseIcon;
    private readonly ChatTabPopup _settings = new();

    private int _shownSelected = -1;
    private bool _scrollToSelected;

    /// <summary>
    /// Collapses the chat window to its tabs and input line, or opens it again. Only the floating chat box shows it.
    /// </summary>
    public readonly ContainerButton CollapseButton;

    /// <summary>
    /// Pops the chat log out into its own window, or docks it back.
    /// </summary>
    public readonly WolfgatePopoutButton PopoutButton;

    /// <summary>
    /// Saves the chat log to a file.
    /// </summary>
    public readonly WolfgateSaveButton SaveButton;

    public ChatTabBar()
    {
        _tabs = UserInterfaceManager.GetUIController<ChatTabsUIController>();

        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = 4;
        Margin = new Thickness(8, 6, 8, 0);

        // Square, so the tabs don't shift when the chevron turns.
        _collapseIcon = new ChatTabChevron
        {
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        };
        // A ContainerButton lacks the button class a Button has, which the stylesheet tints it by.
        CollapseButton = new ContainerButton
        {
            StyleClasses = { ContainerButton.StyleClassButton, StyleClassChatTab },
            Visible = false,
            Children = { _collapseIcon },
        };
        CollapseButton.OnPressed += _ => _tabs.ToggleCollapsed();
        AddChild(CollapseButton);
        ShowCollapsed(false);

        _buttons = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 2,
        };

        // Clips the tabs and scrolls them sideways when they don't fit.
        _strip = new ChatTabStrip(_buttons) { HorizontalExpand = true };
        AddChild(_strip);

        _addButton = new Button
        {
            Text = "+",
            ToolTip = Loc.GetString("wg-chat-tabs-add"),
            StyleClasses = { StyleClassChatTab },
        };
        _addButton.OnPressed += _ => AddTab();
        AddChild(_addButton);

        SaveButton = new WolfgateSaveButton();
        AddChild(SaveButton);

        PopoutButton = new WolfgatePopoutButton();
        AddChild(PopoutButton);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();

        _tabs.TabsChanged += Rebuild;
        _tabs.FilterChanged += Refresh;
        _tabs.UnreadChanged += Refresh;
        Rebuild();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();

        _tabs.TabsChanged -= Rebuild;
        _tabs.FilterChanged -= Refresh;
        _tabs.UnreadChanged -= Refresh;
        _settings.Close();
        _settings.Orphan();
    }

    private void Rebuild()
    {
        _buttons.RemoveAllChildren();

        for (var i = 0; i < _tabs.Tabs.Count; i++)
        {
            var index = i;
            var button = new Button
            {
                ToggleMode = true,
                ToolTip = Loc.GetString("wg-chat-tabs-tab-tooltip"),
                StyleClasses = { StyleClassChatTab },
            };

            button.OnPressed += _ =>
            {
                // The selected tab clicked again opens a collapsed chat.
                if (index == _tabs.Selected && _tabs.Collapsed && CollapseButton.Visible)
                    _tabs.SetCollapsed(false);

                _tabs.Select(index);
                Refresh();
            };
            button.OnKeyBindDown += args =>
            {
                if (args.Function != EngineKeyFunctions.UIRightClick)
                    return;

                OpenSettings(index);
                args.Handle();
            };

            _buttons.AddChild(button);
        }

        _addButton.Disabled = _tabs.Tabs.Count >= ChatTab.MaxTabs;
        _scrollToSelected = true;
        Refresh();
    }

    private void Refresh()
    {
        for (var i = 0; i < _buttons.ChildCount && i < _tabs.Tabs.Count; i++)
        {
            var button = (Button) _buttons.GetChild(i);
            button.Text = _tabs.Label(_tabs.Tabs[i]);
            button.Pressed = i == _tabs.Selected;
        }

        if (_shownSelected == _tabs.Selected)
            return;

        _shownSelected = _tabs.Selected;
        _scrollToSelected = true;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (!_scrollToSelected || _tabs.Selected >= _buttons.ChildCount)
            return;

        // A new button has no size until the next layout.
        var button = _buttons.GetChild(_tabs.Selected);
        if (button.Size.X <= 0 || _strip.Size.X <= 0)
            return;

        _scrollToSelected = false;
        _strip.ScrollIntoView(button.Position.X, button.Position.X + button.Size.X);
    }

    /// <summary>
    /// Shows the collapse button as open, pointing up to roll the log up, or as collapsed, pointing down to let it down.
    /// </summary>
    public void ShowCollapsed(bool collapsed)
    {
        _collapseIcon.Direction = collapsed ? ChatTabChevronDirection.Down : ChatTabChevronDirection.Up;
        CollapseButton.ToolTip = Loc.GetString(collapsed ? "wg-chat-tabs-expand" : "wg-chat-tabs-collapse");
    }

    private void AddTab()
    {
        // The new tab's button has no position until the next layout, so the popup opens under the add button.
        if (_tabs.Add() is { } index)
            OpenSettings(index, _addButton);
    }

    /// <summary>
    /// Opens the settings popup for a tab, under its button or another control.
    /// </summary>
    public void OpenSettings(int index, Control? anchor = null)
    {
        if (Root == null || index < 0 || index >= _buttons.ChildCount)
            return;

        // The popup opens in whichever OS window the bar is in.
        if (_settings.Parent != Root.ModalRoot)
        {
            _settings.Orphan();
            Root.ModalRoot.AddChild(_settings);
        }

        anchor ??= _buttons.GetChild(index);
        _settings.SetTab(index);
        _settings.Open(UIBox2.FromDimensions(anchor.GlobalPosition + new Vector2(0, anchor.Size.Y), Vector2.One));
    }
}
