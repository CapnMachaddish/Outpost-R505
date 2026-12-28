using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.AiCockpit;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.AiCockpit;

/// <summary>A search line and what it found, each a button that moves the AI's view there. Enter searches.</summary>
public sealed class WGAiFindWindow : FancyWindow
{
    private const int MaxText = 40;

    /// <summary>Raised with a message for the server.</summary>
    public event Action<BoundUserInterfaceMessage>? OnSend;

    private readonly LineEdit _text;
    private readonly BoxContainer _found;

    public WGAiFindWindow()
    {
        Title = Loc.GetString("wg-ai-find-title");
        SetSize = new Vector2(560, 420);
        MinSize = new Vector2(280, 240);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(8),
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        ContentsContainer.AddChild(root);

        var line = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, HorizontalExpand = true };
        _text = new LineEdit
        {
            PlaceHolder = Loc.GetString("wg-ai-find-placeholder"),
            HorizontalExpand = true,
            IsValid = text => text.Length <= MaxText,
        };
        _text.OnTextEntered += _ => Search();
        line.AddChild(_text);
        var search = new Button { Text = Loc.GetString("wg-ai-find-search") };
        search.OnPressed += _ => Search();
        line.AddChild(search);
        root.AddChild(line);

        _found = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
        var scroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Margin = new Thickness(0, 6, 0, 0) };
        scroll.AddChild(_found);
        root.AddChild(scroll);
    }

    protected override void Opened()
    {
        base.Opened();
        _text.GrabKeyboardFocus();
    }

    public void UpdateState(WGAiFindState state)
    {
        _found.RemoveAllChildren();
        if (state.Text.Length > 0 && state.Found.Count == 0)
        {
            _found.AddChild(new Label { Text = Loc.GetString("wg-ai-find-none") });
            return;
        }

        for (var i = 0; i < state.Found.Count; i++)
        {
            var index = i;
            var found = state.Found[i];
            var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, HorizontalExpand = true };
            var icon = WGFontAwesome.Label(found.Kind switch
            {
                WGAiFoundKind.Room => "location-dot",
                WGAiFoundKind.Person => "user",
                _ => "gears",
            }, 11);
            icon.MinWidth = 24;
            row.AddChild(icon);

            var name = found.Count > 1
                ? Loc.GetString("wg-ai-find-many", ("name", found.Name), ("count", found.Count))
                : found.Name;
            var go = new ContainerButton
            {
                ToolTip = name,
                HorizontalExpand = true,
                SizeFlagsStretchRatio = 3,
                Margin = new Thickness(0, 1),
            };
            go.AddStyleClass(ContainerButton.StyleClassButton);
            go.AddChild(new WGAiFindLine(name));
            go.OnPressed += _ => OnSend?.Invoke(new WGAiGoToMessage(index));
            row.AddChild(go);

            var where = found.Near is { } near
                ? Loc.GetString("wg-ai-find-near", ("place", near), ("distance", found.Distance))
                : Loc.GetString("wg-ai-find-distance", ("distance", found.Distance));
            row.AddChild(new WGAiFindLine(where, "LabelSubText")
            {
                ToolTip = where,
                MouseFilter = MouseFilterMode.Pass,
                HorizontalExpand = true,
                SizeFlagsStretchRatio = 2,
                VerticalAlignment = VAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
            });
            _found.AddChild(row);
        }
    }

    private void Search() => OnSend?.Invoke(new WGAiFindMessage(_text.Text));
}
