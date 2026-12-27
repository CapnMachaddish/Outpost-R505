using Content.Client.Stylesheets;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.ChatTabs;

/// <summary>The muted automated speakers in the filter popup, each with a button to unmute it. Hidden while there are none.</summary>
public sealed class WGMutedSpeakersPanel : BoxContainer
{
    private const float MaxListHeight = 140;

    private readonly ChatTabsUIController _tabs;
    private readonly BoxContainer _rows;

    /// <summary>The rows of muted speakers, for tests.</summary>
    public BoxContainer Rows => _rows;

    public WGMutedSpeakersPanel()
    {
        _tabs = UserInterfaceManager.GetUIController<ChatTabsUIController>();
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 2;
        Margin = new Thickness(0, 6, 0, 0);

        AddChild(new Label { Text = Loc.GetString("wg-chat-muted-title"), StyleClasses = { StyleNano.StyleClassLabelKeyText } });
        _rows = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 1, HorizontalExpand = true };
        AddChild(new ScrollContainer
        {
            HScrollEnabled = false,
            ReturnMeasure = true,
            MaxHeight = MaxListHeight,
            Children = { _rows },
        });
        Refresh();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _tabs.MutedChanged += Refresh;
        Refresh();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _tabs.MutedChanged -= Refresh;
    }

    private void Refresh()
    {
        Visible = _tabs.MutedSpeakers.Count > 0;
        _rows.RemoveAllChildren();
        foreach (var name in _tabs.MutedSpeakers)
        {
            var unmute = new Button { Text = Loc.GetString("wg-chat-muted-unmute") };
            unmute.OnPressed += _ => _tabs.Unmute(name);
            _rows.AddChild(new BoxContainer
            {
                Orientation = LayoutOrientation.Horizontal,
                SeparationOverride = 4,
                Children =
                {
                    new Label { Text = name, HorizontalExpand = true, ClipText = true },
                    unmute,
                },
            });
        }
    }
}
