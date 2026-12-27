using System.Linq;
using Content.Client._WG.FontAwesome;
using Content.Shared._WG.PlayerPanel;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.PlayerPanel.Sections;

/// <summary>The Tools tab: every staff verb and smite by name, under its group, with a search and a star to pin it.</summary>
public sealed partial class WGToolsControl : WGPlayerPanelSectionControl
{
    [Dependency] private IEntityManager _entMan = default!;

    private readonly LineEdit _search = new() { HorizontalExpand = true, SetHeight = WGPlayerPanelSizes.Button, MinWidth = WGPlayerPanelSizes.SearchMin };
    private readonly BoxContainer _list = WGPlayerPanelParts.Stack(2);
    private readonly List<(Label Heading, WGPanelGrid Grid, List<WGToolRow> Rows)> _groups = new();
    private readonly RichTextLabel _nothing = Note(Loc.GetString("wg-player-panel-tools-nothing"));
    private readonly WGPanelBlock _block;
    private WGPlayerPanelClientSystem? _memory;
    private WGPlayerPanelToolsData? _tools;
    private bool _focus;

    public override string Id => WGPlayerPanelIds.Tools;

    /// <summary>How many tools the search leaves, the pinned ones counted once, for tests.</summary>
    public int ShownTools { get; private set; }

    /// <summary>Every row, the pinned ones first, for tests.</summary>
    public IEnumerable<WGToolRow> ToolRows => _groups.SelectMany(group => group.Rows);

    public WGToolsControl()
    {
        _search.PlaceHolder = Loc.GetString("wg-player-panel-tools-search");
        _search.OnTextChanged += _ => Narrow();
        _block = new WGPanelBlock(Loc.GetString("wg-player-panel-heading-all-tools"), WGPlayerPanelSizes.SearchMax, _search);
        _block.AddChild(_list);
        _block.AddChild(_nothing);
    }

    protected override void Build()
    {
        AddChild(_block);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _memory ??= _entMan.System<WGPlayerPanelClientSystem>();
        _memory.FavoritesChanged += FavoritesChanged;
        FavoritesChanged();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_memory != null)
            _memory.FavoritesChanged -= FavoritesChanged;
    }

    public override void TabOpened()
    {
        _focus = true;
        Focus();
    }

    /// <summary>Puts the keyboard into the search, once it is on screen.</summary>
    private void Focus()
    {
        if (!_focus || _tools == null || !_search.VisibleInTree)
            return;

        _focus = false;
        _search.GrabKeyboardFocus();
    }

    protected override void WidthChanged()
    {
        foreach (var (_, grid, _) in _groups)
        {
            grid.Columns = Wide ? 2 : 1;
        }
    }

    protected override void Show(WGPlayerPanelData data)
    {
        if (data is not WGPlayerPanelToolsData tools)
            return;

        if (_tools == null || _tools.NoBody != tools.NoBody || !_tools.Tools.Select(Mark).SequenceEqual(tools.Tools.Select(Mark)))
        {
            _tools = tools;
            Rebuild();
        }

        Focus();
    }

    private static (string, string, string, string, bool) Mark(WGPlayerPanelTool tool)
    {
        return (tool.Key, tool.Name, tool.Group, tool.Description, tool.Warns);
    }

    private void Rebuild()
    {
        _list.RemoveAllChildren();
        _groups.Clear();
        if (_tools == null)
            return;

        if (_tools.NoBody)
        {
            _list.AddChild(Note(Loc.GetString("wg-player-panel-tools-no-body")));
            _nothing.Visible = false;
            _block.Count = null;
            return;
        }

        AddGroup(Loc.GetString("wg-player-panel-heading-pinned-tools"), new List<WGPlayerPanelTool>());
        string? group = null;
        foreach (var tool in _tools.Tools)
        {
            if (tool.Group != group)
            {
                group = tool.Group;
                AddGroup(group, _tools.Tools.Where(other => other.Group == tool.Group).ToList());
            }
        }

        FavoritesChanged();
    }

    private void AddGroup(string name, List<WGPlayerPanelTool> tools)
    {
        var heading = WGPlayerPanelParts.Label(name, WGPanelStyle.Small);
        heading.Margin = new Thickness(0, 6, 0, 0);
        var grid = new WGPanelGrid(12, 2) { Columns = Wide ? 2 : 1 };
        var rows = new List<WGToolRow>();
        foreach (var tool in tools)
        {
            rows.Add(MakeRow(tool, grid));
        }

        _list.AddChild(heading);
        _list.AddChild(grid);
        _groups.Add((heading, grid, rows));
    }

    private WGToolRow MakeRow(WGPlayerPanelTool tool, WGPanelGrid grid)
    {
        var row = new WGToolRow(tool,
            tool.Warns ? Loc.GetString("wg-player-panel-tool-warning", ("tool", tool.Name)) : null,
            confirmed => Run("Use", new WGPlayerPanelTextArgs(tool.Key), confirmed),
            () => _memory?.ToggleFavorite(tool));
        grid.AddChild(row);
        return row;
    }

    /// <summary>Lists the pinned tools on top, in the order of the Quick Actions, and sets every star.</summary>
    private void FavoritesChanged()
    {
        if (_memory == null || _tools == null || _groups.Count == 0)
            return;

        var pinned = _memory.Favorites().Select(favorite => favorite.Key).ToList();
        var top = _groups[0];
        if (!top.Rows.Select(row => row.Tool.Key).SequenceEqual(pinned.Where(key => _tools.Tools.Any(tool => tool.Key == key))))
        {
            top.Grid.RemoveAllChildren();
            top.Rows.Clear();
            foreach (var key in pinned)
            {
                if (_tools.Tools.FirstOrDefault(tool => tool.Key == key) is { } tool)
                    top.Rows.Add(MakeRow(tool, top.Grid));
            }
        }

        foreach (var row in ToolRows)
        {
            row.SetPinned(pinned.Contains(row.Tool.Key));
        }

        Narrow();
    }

    /// <summary>Searches as if it had been typed.</summary>
    public void Search(string text)
    {
        _search.Text = text;
        Narrow();
    }

    /// <summary>Hides what the search leaves out. A group's name finds the whole group.</summary>
    private void Narrow()
    {
        if (_tools == null || _tools.NoBody)
            return;

        var search = _search.Text.Trim();
        ShownTools = 0;
        for (var i = 0; i < _groups.Count; i++)
        {
            var (heading, grid, rows) = _groups[i];
            var all = search.Length == 0 || (heading.Text ?? string.Empty).Contains(search, StringComparison.CurrentCultureIgnoreCase);
            var any = false;
            foreach (var row in rows)
            {
                row.Visible = all
                              || row.Tool.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                              || row.Tool.Description.Contains(search, StringComparison.CurrentCultureIgnoreCase);
                any |= row.Visible;
                // The first group lists the pinned ones again.
                if (row.Visible && i > 0)
                    ShownTools++;
            }

            heading.Visible = any;
            grid.Visible = any;
        }

        _nothing.Visible = ShownTools == 0;
        _block.Count = search.Length > 0
            ? Loc.GetString("wg-player-panel-tools-count", ("shown", ShownTools), ("total", _tools.Tools.Count))
            : _tools.Tools.Count.ToString();
    }
}

/// <summary>One tool: the whole row runs it, and the star at its end pins it. One that warns asks first.</summary>
public sealed class WGToolRow : Control
{
    public readonly WGPlayerPanelTool Tool;
    public readonly Button Button;
    public readonly Label NameLabel;
    public readonly WGPanelKey Star;

    public WGToolRow(WGPlayerPanelTool tool, string? warning, Action<bool> pressed, Action pinned)
    {
        Tool = tool;
        HorizontalExpand = true;
        SetHeight = WGPlayerPanelSizes.Button;
        NameLabel = WGPlayerPanelParts.Label(tool.Name, WGPanelStyle.Text);
        NameLabel.ClipText = true;
        NameLabel.HorizontalExpand = true;
        Star = new WGPanelKey("star", string.Empty, pinned) { SetWidth = WGPlayerPanelSizes.Button };
        Button = WGPlayerPanelParts.Bare(warning, pressed);
        Button.AddStyleClass(WGPanelStyle.Row);
        Button.HorizontalExpand = true;
        Button.ToolTip = tool.Description.Length > 0 ? string.Concat(tool.Name, "\n", tool.Description) : tool.Name;
        WGPanelToolTip.Use(Button, false);
        var face = WGPlayerPanelParts.Side(WGPlayerPanelSizes.IconGap,
            new WGPanelIcon(tool.Warns ? WGPlayerPanelParts.WarningIcon : null, WGPanelStyle.Caution),
            NameLabel,
            Star);
        face.HorizontalExpand = true;
        Button.AddChild(face);
        AddChild(Button);
    }

    public void SetPinned(bool pinned)
    {
        Star.Icon.Set("star", pinned ? WGPanelStyle.Accent : WGPanelStyle.Muted, pinned ? WGFontAwesomeStyle.Solid : WGFontAwesomeStyle.Regular);
        Star.ToolTip = Loc.GetString(pinned ? "wg-player-panel-tools-unpin" : "wg-player-panel-tools-pin");
    }
}
