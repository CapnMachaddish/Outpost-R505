using System.Linq;
using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.GhostHide;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;

namespace Content.Client._WG.GhostHide;

/// <summary>
/// The Hidden Players panel for staff: the hides players asked to have undone, then all the others, with a search and a button
/// that undoes one or all that are ticked.
/// </summary>
public sealed class WGGhostHidePanel : DefaultWindow
{
    private readonly WolfgateSkin _skin;
    private readonly BoxContainer _list;
    private readonly Label _status;
    private readonly HashSet<int> _picked = new();
    private WGGhostHideEuiState _state = new();
    private bool _searched;

    public event Action? Refresh;
    public event Action<List<int>>? Undo;

    /// <summary>The search, the button for what is ticked and the button of each hide listed now, for tests.</summary>
    public readonly LineEdit Search;
    public readonly WGWarnButton UndoPicked;
    public readonly Dictionary<int, WGWarnButton> Buttons = new();

    public WGGhostHidePanel()
    {
        _skin = WolfgateSkins.Get(IoCManager.Resolve<IConfigurationManager>().GetCVar(WolfgateCVars.UiStyle));
        Title = Loc.GetString("wg-ghost-hide-panel-title");
        MinSize = new Vector2(520, 320);
        SetSize = new Vector2(760, 560);

        var column = Down(6);
        Contents.AddChild(column);
        var tools = Across();
        column.AddChild(tools);
        Search = new LineEdit { HorizontalExpand = true, PlaceHolder = Loc.GetString("wg-ghost-hide-panel-search") };
        Search.OnTextChanged += _ => Fill();
        tools.AddChild(Search);
        var refresh = new Button { Text = Loc.GetString("wg-ghost-hide-panel-refresh") };
        refresh.OnPressed += _ => Refresh?.Invoke();
        tools.AddChild(refresh);

        _list = Down(4);
        column.AddChild(new PanelContainer
        {
            VerticalExpand = true,
            PanelOverride = new StyleBoxFlat { BackgroundColor = _skin.Ink, BorderColor = _skin.EdgeSoft, BorderThickness = new Thickness(1) },
            Children =
            {
                new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, HorizontalExpand = true, Margin = new Thickness(6), Children = { _list } },
            },
        });

        var foot = Across();
        column.AddChild(foot);
        _status = new Label { HorizontalExpand = true, ClipText = true, FontColorOverride = _skin.TextMuted };
        foot.AddChild(_status);
        UndoPicked = new WGWarnButton { Warning = Loc.GetString("wg-ghost-hide-panel-undo-warning") };
        UndoPicked.OnConfirmed += _ => Undo?.Invoke(_picked.ToList());
        foot.AddChild(UndoPicked);
        Fill();
    }

    public void SetState(WGGhostHideEuiState state)
    {
        _state = state;
        if (!_searched)
        {
            _searched = true;
            Search.Text = state.Search;
        }

        Fill();
    }

    private void Fill()
    {
        _list.RemoveAllChildren();
        Buttons.Clear();
        var words = Search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = _state.Rows.Where(row => words.All(word => Matches(row, word))).ToList();

        // Nothing is undone that isn't in view.
        _picked.IntersectWith(found.Select(row => row.Id));
        Section("wg-ghost-hide-panel-requests", "envelope", found.Where(row => row.Requested != null).OrderBy(row => row.Requested), "wg-ghost-hide-panel-no-requests");
        Section("wg-ghost-hide-panel-hides", "eye-slash", found.Where(row => row.Requested == null).OrderByDescending(row => row.Id), "wg-ghost-hide-panel-no-hides");
        _status.Text = _state.Loading ? Loc.GetString("wg-ghost-hide-panel-loading")
            : _state.Status ?? (_state.More ? Loc.GetString("wg-ghost-hide-panel-more", ("count", _state.Rows.Count)) : string.Empty);
        ShowPicked();
    }

    private static bool Matches(WGGhostHideRow row, string word)
    {
        return Has(row.Player) || Has(row.PlayerCharacter) || Has(row.Hidden) || Has(row.HiddenCharacter) || Has(row.Note);

        bool Has(string text) => text.Contains(word, StringComparison.CurrentCultureIgnoreCase);
    }

    private void Section(string title, string icon, IEnumerable<WGGhostHideRow> rows, string none)
    {
        var listed = rows.ToList();
        var head = Across();
        var mark = WGFontAwesome.Label(icon, 13);
        mark.FontColorOverride = _skin.Accent;
        head.AddChild(mark);
        head.AddChild(new Label { Text = Loc.GetString(title, ("count", listed.Count)), FontColorOverride = _skin.Accent });
        _list.AddChild(head);
        if (listed.Count == 0)
            _list.AddChild(new Label { Text = Loc.GetString(none), FontColorOverride = _skin.TextMuted });

        foreach (var row in listed)
        {
            _list.AddChild(Row(row));
        }
    }

    private PanelContainer Row(WGGhostHideRow row)
    {
        var line = Across();
        var pick = new CheckBox { Pressed = _picked.Contains(row.Id), Disabled = !_state.CanUndo, ToolTip = Loc.GetString("wg-ghost-hide-panel-pick") };
        pick.OnToggled += args =>
        {
            if (args.Pressed)
                _picked.Add(row.Id);
            else
                _picked.Remove(row.Id);
            ShowPicked();
        };
        line.AddChild(pick);

        var text = Down(1);
        line.AddChild(text);
        Say(text, Loc.GetString("wg-ghost-hide-panel-row", ("player", row.Player), ("playerCharacter", row.PlayerCharacter),
            ("hidden", row.Hidden), ("hiddenCharacter", row.HiddenCharacter)), _skin.Text);
        var dates = Loc.GetString("wg-ghost-hide-panel-hidden-at", ("date", Date(row.Created)));
        if (row.Requested is { } requested)
            dates = Loc.GetString("wg-ghost-hide-panel-asked-at", ("hidden", dates), ("date", Date(requested)));
        Say(text, dates, _skin.TextMuted);
        if (row.Note.Length > 0)
            Say(text, Loc.GetString("wg-ghost-hide-panel-note", ("note", row.Note)), _skin.Caution);

        var undo = new WGWarnButton
        {
            Text = Loc.GetString("wg-ghost-hide-panel-undo"),
            Warning = Loc.GetString("wg-ghost-hide-panel-undo-warning"),
            Disabled = !_state.CanUndo || _state.Loading,
            ToolTip = _state.CanUndo ? null : Loc.GetString("wg-ghost-hide-panel-read-only"),
            VerticalAlignment = VAlignment.Center,
        };
        undo.OnConfirmed += _ => Undo?.Invoke(new List<int> { row.Id });
        Buttons[row.Id] = undo;
        line.AddChild(undo);
        return new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = _skin.GlassRaised,
                BorderColor = row.Requested != null ? _skin.Caution : _skin.EdgeSoft,
                BorderThickness = new Thickness(3, 0, 0, 0),
                ContentMarginLeftOverride = 8,
                ContentMarginRightOverride = 6,
                ContentMarginTopOverride = 4,
                ContentMarginBottomOverride = 4,
            },
            Children = { line },
        };
    }

    private void ShowPicked()
    {
        UndoPicked.Text = Loc.GetString("wg-ghost-hide-panel-undo-picked", ("count", _picked.Count));
        UndoPicked.Disabled = _picked.Count == 0 || !_state.CanUndo || _state.Loading;
        UndoPicked.ToolTip = _state.CanUndo ? null : Loc.GetString("wg-ghost-hide-panel-read-only");
    }

    private static string Date(DateTime time) => time.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    private static void Say(BoxContainer column, string text, Color color)
    {
        var line = new RichTextLabel { HorizontalExpand = true };
        line.SetMessage(text, color);
        column.AddChild(line);
    }

    private static BoxContainer Across() => new() { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };

    private static BoxContainer Down(int gap)
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = gap, HorizontalExpand = true };
    }
}
