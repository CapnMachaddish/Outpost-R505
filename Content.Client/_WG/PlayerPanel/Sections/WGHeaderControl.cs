using System.Linq;
using Content.Shared._WG.PlayerPanel;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.PlayerPanel.Sections;

/// <summary>
/// The Quick Actions: what the viewer does themselves, then what the player notices, always in the same places. The
/// player's status row and the pinned tools are its as well; the window puts them into the header and under the actions.
/// </summary>
public sealed partial class WGHeaderControl : WGPlayerPanelSectionControl
{
    [Dependency] private IEntityManager _entMan = default!;

    private readonly Label _title = WGPlayerPanelParts.Label(Loc.GetString("wg-player-panel-heading-quick"), WGPanelStyle.Heading);
    private readonly Label _youCaption = Caption("wg-player-panel-quick-you");
    private readonly Label _playerCaption = Caption("wg-player-panel-quick-player");
    private readonly BoxContainer _you = WGPlayerPanelParts.Stack(2);
    private readonly BoxContainer _player = WGPlayerPanelParts.Stack(2);
    private readonly Control _gap = new() { SetHeight = 6 };
    private readonly Control _divider = WGPlayerPanelParts.Divider(WGPanelStyle.EdgeSoft, true);
    private readonly List<(Button Button, string Action, string? ToolTip)> _actions = new();
    private Button? _freeze;
    private Button? _unfreeze;

    private readonly WGPanelChip _state = new() { Visible = false };
    private readonly WGPanelChip _frozenChip = new() { Visible = false };
    private readonly Label _username = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Mono);
    private readonly Label _details = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Text);
    private readonly Label _connection = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Small);

    private WGPlayerPanelClientSystem? _memory;
    private string? _pinnedShown;
    private bool _frozen;
    private bool _icons;

    public override string Id => WGPlayerPanelIds.Header;

    /// <summary>The buttons don't wait for the player's state.</summary>
    public override bool ShownAtOnce => true;

    /// <summary>How and where the player is, for the window's header.</summary>
    public readonly WGPanelSqueezeRow Status = new() { Separation = 8, SetHeight = WGPlayerPanelSizes.StatusRow, HorizontalExpand = true };

    /// <summary>The tools the viewer pinned, for the part of the column that scrolls.</summary>
    public readonly BoxContainer Pinned = WGPlayerPanelParts.Stack(2);

    /// <summary>The buttons of the column that are always there, for tests.</summary>
    public IEnumerable<Button> Actions => _actions.Select(action => action.Button);

    /// <summary>Raised with a text for the clipboard.</summary>
    public event Action<string>? OnCopy;

    public WGHeaderControl()
    {
        SeparationOverride = 0;
        _title.SetHeight = WGPlayerPanelSizes.QuickTitle;
        _frozenChip.Set("snowflake", Loc.GetString("wg-player-panel-frozen"), WGPanelStyle.Accent, WGPanelStyle.Accent);
        _details.MouseFilter = MouseFilterMode.Pass;
        var copy = new WGPanelKey("copy", Loc.GetString("wg-player-panel-copy"), () => OnCopy?.Invoke(View.Username))
        {
            SetHeight = WGPlayerPanelSizes.StatusRow,
        };
        Status.AddChild(_state);
        Status.AddChild(_frozenChip);
        Status.AddChild(_username);
        Status.AddChild(copy);
        Status.AddChild(_details);
        Status.AddChild(_connection);
        Status.Fill(_details);
        Status.Shrink(_details);
        // Only a very long username in a very narrow window comes to these two.
        Status.Shrink(_connection);
        Status.Shrink(_username);
    }

    private static Label Caption(string text)
    {
        var caption = WGPlayerPanelParts.Label(Loc.GetString(text), WGPanelStyle.Small);
        caption.SetHeight = WGPlayerPanelSizes.Caption;
        return caption;
    }

    protected override void Build()
    {
        AddChild(_title);
        AddChild(_youCaption);
        AddChild(_you);
        AddChild(_gap);
        AddChild(_divider);
        AddChild(_playerCaption);
        AddChild(_player);
        Add(_you, "GoTo", "location-arrow");
        Add(_you, "Follow", "eye");
        Add(_you, "Inspect", "magnifying-glass");
        Add(_player, "AHelp", "comment");
        Add(_player, "Bring", "hand");
        _freeze = Add(_player, "Freeze", "snowflake");
        _unfreeze = Add(_player, "Unfreeze", "snowflake");
        Add(_player, "SecondChance", "heart-pulse", Loc.GetString("wg-player-panel-second-chance-tooltip"));
        LookIcons();
    }

    private Button Add(BoxContainer group, string action, string icon, string? toolTip = null)
    {
        var button = ActionButton(action, icon, toolTip: toolTip, wide: true);
        WGPanelToolTip.Use(button, true);
        _actions.Add((button, action, toolTip));
        group.AddChild(button);
        return button;
    }

    /// <summary>Shows the column as icons, which name themselves in their tooltips.</summary>
    public void SetIcons(bool icons)
    {
        if (_icons == icons)
            return;

        _icons = icons;
        LookIcons();
        ShowButtons();
        ShowPinned();
    }

    private void LookIcons()
    {
        _title.Visible = !_icons;
        _divider.Visible = _icons;
        foreach (var (button, _, _) in _actions)
        {
            if (WGPlayerPanelParts.FaceOf(button) is { } face)
                face.Text.Visible = !_icons;

            if (_icons && !button.HasStyleClass(WGPanelStyle.Tight))
                button.AddStyleClass(WGPanelStyle.Tight);
            else if (!_icons)
                button.RemoveStyleClass(WGPanelStyle.Tight);
        }
    }

    protected override void SubjectChanged()
    {
        // Somebody else's until the new data is in.
        Status.Modulate = Color.White.WithAlpha(0.35f);
        _frozen = false;
        _pinnedShown = null;
        Disarm(Pinned);
    }

    protected override void ViewChanged()
    {
        _username.Text = View.Username;
        ShowButtons();
        ShowPinned();
    }

    private void ShowButtons()
    {
        if (_freeze != null && _unfreeze != null)
        {
            // Two buttons in one place.
            _freeze.Visible = !_frozen && Listed("Freeze");
            _unfreeze.Visible = _frozen && Listed("Unfreeze");
        }

        foreach (var (button, action, toolTip) in _actions)
        {
            var name = WGPlayerPanelParts.TextOf(button);
            var more = Reason(action) ?? toolTip;
            button.ToolTip = more == null ? name : _icons ? string.Concat(name, "\n", more) : more;
        }

        _youCaption.Visible = !_icons && _you.Children.Any(child => child.Visible);
        _playerCaption.Visible = !_icons && _player.Children.Any(child => child.Visible);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        // The system outlives the window, so it is only listened to while the column is shown.
        _memory ??= _entMan.System<WGPlayerPanelClientSystem>();
        _memory.FavoritesChanged += ShowPinned;
        ShowPinned();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_memory != null)
            _memory.FavoritesChanged -= ShowPinned;
    }

    protected override void Show(WGPlayerPanelData data)
    {
        if (data is not WGPlayerPanelHeaderData header)
            return;

        Status.Modulate = Color.White;
        var state = header.State.ToString().ToLowerInvariant();
        var color = WGPanelStyle.ColorOf(header.State);
        _state.Visible = true;
        _state.Set(IconOf(header.State), Loc.GetString($"wg-player-panel-state-{state}"), color, color);
        _frozenChip.Visible = header.Frozen;

        var details = header.Job;
        if (header.Company.Length > 0)
            details = details.Length > 0 ? $"{details}, {header.Company}" : header.Company;

        if (header.Place.Length > 0)
            details = details.Length > 0 ? $"{details} · {header.Place}" : header.Place;

        _details.Text = details;
        _details.ToolTip = details;

        var parts = new List<string>();
        if (header.Ping is { } ping)
            parts.Add(Loc.GetString("wg-player-panel-ping", ("ping", ping)));

        if (header.ConnectedMinutes is { } connected)
            parts.Add(Loc.GetString("wg-player-panel-connected", ("minutes", connected)));

        if (header.IdleMinutes is { } idle)
            parts.Add(Loc.GetString("wg-player-panel-idle", ("minutes", idle)));

        _connection.Text = string.Join(" · ", parts);
        _connection.Visible = parts.Count > 0;

        _frozen = header.Frozen;
        ShowButtons();
    }

    private static string IconOf(WGPlayerPanelState state)
    {
        return state switch
        {
            WGPlayerPanelState.Alive => "heart",
            WGPlayerPanelState.Hurt => "heart-crack",
            WGPlayerPanelState.Critical => "heart-pulse",
            WGPlayerPanelState.Dead => "skull",
            WGPlayerPanelState.Ghost => "ghost",
            _ => "circle-minus",
        };
    }

    /// <summary>
    /// The pinned tools. They run through the Tools section, which has to be there and fit what is open. The buttons stay
    /// while nothing about them changes.
    /// </summary>
    private void ShowPinned()
    {
        if (_memory == null)
            return;

        Pinned.Visible = HasTab(WGPlayerPanelIds.Tools);
        var allowed = Allowed("Use", WGPlayerPanelIds.Tools);
        var favorites = _memory.Favorites();
        var state = new List<string> { _icons ? "icons" : "names", allowed ? "on" : "off" };
        state.AddRange(favorites.Select(favorite => $"{favorite.Warns} {favorite.Key} {favorite.Name}"));
        var shown = string.Join("\n", state);
        if (shown == _pinnedShown)
            return;

        _pinnedShown = shown;
        Pinned.RemoveAllChildren();
        if (_icons)
        {
            // Every tool would be the same star here, so one star leads to them.
            Pinned.AddChild(new WGPanelKey("star", Loc.GetString("wg-player-panel-pinned-open"), () => OpenTab(WGPlayerPanelIds.Tools), WGPanelStyle.Accent)
            {
                HorizontalAlignment = HAlignment.Center,
            });
            return;
        }

        Pinned.AddChild(Caption("wg-player-panel-quick-pinned"));
        if (favorites.Count == 0)
        {
            Pinned.AddChild(Small(Loc.GetString("wg-player-panel-pinned-empty")));
            return;
        }

        foreach (var favorite in favorites)
        {
            var key = favorite.Key;
            var button = MakeButton(
                favorite.Name,
                favorite.Warns ? Loc.GetString("wg-player-panel-tool-warning", ("tool", favorite.Name)) : null,
                confirmed => RunFor(WGPlayerPanelIds.Tools, "Use", new WGPlayerPanelTextArgs(key), confirmed),
                favorite.Warns ? WGPlayerPanelParts.WarningIcon : null,
                wide: true);
            WGPlayerPanelParts.SetOff(button, !allowed);
            if (Reason("Use", WGPlayerPanelIds.Tools) is { } reason)
                button.ToolTip = string.Concat(favorite.Name, "\n", reason);

            WGPanelToolTip.Use(button, true);
            Pinned.AddChild(button);
        }
    }
}
