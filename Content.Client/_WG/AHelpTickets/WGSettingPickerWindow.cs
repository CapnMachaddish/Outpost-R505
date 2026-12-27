using System.Numerics;
using Content.Client._WG.Options;
using Content.Client.UserInterface.Systems.EscapeMenu;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._WG.AHelpTickets;

/// <summary>Picks a setting from the options window, searched by name or tab, to share in a ticket as a link.</summary>
public sealed partial class WGSettingPickerWindow : DefaultWindow
{
    [Dependency] private IUserInterfaceManager _ui = default!;

    private readonly LineEdit _search;
    private readonly BoxContainer _list;
    private readonly List<WGOptionsSetting> _settings;

    /// <summary>The staffer picked a setting, by its key.</summary>
    public event Action<string>? Picked;

    /// <param name="hint">The line under the search box, saying what picking one does.</param>
    public WGSettingPickerWindow(string hint = "wg-ahelp-setting-hint")
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("wg-ahelp-setting-title");
        SetSize = new Vector2(420, 500);

        _settings = _ui.GetUIController<OptionsUIController>().WgSettings();

        _search = new LineEdit { PlaceHolder = Loc.GetString("wg-ahelp-setting-search"), HorizontalExpand = true };
        _search.OnTextChanged += _ => Populate();
        _list = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };

        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
        box.AddChild(_search);
        box.AddChild(new Label { Text = Loc.GetString(hint), StyleClasses = { "LabelSubText" } });
        box.AddChild(new ScrollContainer
        {
            VerticalExpand = true,
            HScrollEnabled = false,
            ReserveScrollbarSpace = true,
            Children = { _list },
        });
        Contents.AddChild(box);

        Populate();
        _search.GrabKeyboardFocus();
    }

    /// <summary>The settings that match the search, under the tab and section they sit in.</summary>
    private void Populate()
    {
        _list.RemoveAllChildren();
        var search = _search.Text.Trim();
        string? path = null;
        foreach (var setting in _settings)
        {
            if (search.Length > 0
                && !setting.Label.Contains(search, StringComparison.OrdinalIgnoreCase)
                && !setting.Path.Contains(search, StringComparison.OrdinalIgnoreCase))
                continue;

            if (setting.Path != path)
            {
                path = setting.Path;
                _list.AddChild(new Label { Text = path, StyleClasses = { "LabelSubText" }, ClipText = true, Margin = new Thickness(0, 4, 0, 0) });
            }

            var key = setting.Key;
            var button = new Button { Text = setting.Label, ToolTip = setting.Label, ClipText = true, HorizontalExpand = true, StyleClasses = { "OpenBoth" } };
            button.OnPressed += _ =>
            {
                Picked?.Invoke(key);
                Close();
            };
            _list.AddChild(button);
        }

        if (_list.ChildCount == 0)
            _list.AddChild(new Label { Text = Loc.GetString("wg-ahelp-setting-none"), StyleClasses = { "LabelSubText" } });
    }
}
