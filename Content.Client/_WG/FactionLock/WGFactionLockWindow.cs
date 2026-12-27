using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.Administration.Systems;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.FactionLock;
using Content.Shared.Administration;
using Content.Shared.Eui;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.FactionLock;

/// <summary>
/// The staff panel for faction locks: a player search on top, then the player's characters with their locks, and what
/// staff changed lately.
/// </summary>
public sealed partial class WGFactionLockWindow : FancyWindow
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    /// <summary>How long after the last key the server is asked for accounts that are offline.</summary>
    private const float AskDelay = 0.3f;
    private const int MaxMatches = 40;

    private readonly AdminSystem _admin;
    private readonly LineEdit _search = new() { HorizontalExpand = true };
    private readonly ScrollContainer _matchScroll;
    private readonly BoxContainer _matches = Stack(2);
    private readonly BoxContainer _player = Stack(6);
    private readonly Label _name = new() { StyleClasses = { StyleBase.StyleClassLabelHeading }, HorizontalExpand = true, ClipText = true };
    private readonly RichTextLabel _place = Note();
    private readonly RichTextLabel _rights = Note();
    private readonly LineEdit _reason = new() { HorizontalExpand = true };
    private readonly BoxContainer _characters = Stack(6);
    private readonly RichTextLabel _empty = Note();
    private readonly BoxContainer _changes = Stack(2);
    private readonly RichTextLabel _result = new() { HorizontalExpand = true };
    private readonly Dictionary<int, WGFactionLockRow> _rows = new();

    private WGFactionLockEuiState _state = new();
    private WGFactionLockFoundMessage? _found;
    private float _askIn;

    /// <summary>Raised with a message for the server.</summary>
    public event Action<EuiMessageBase>? OnMessage;

    /// <summary>The button that clears every lock of the player.</summary>
    public readonly WGWarnButton ClearAll = new();

    /// <summary>The characters shown, by slot.</summary>
    public IEnumerable<WGFactionLockRow> Rows => _characters.Children.OfType<WGFactionLockRow>();

    /// <summary>The players the search offers now, in order.</summary>
    public readonly List<NetUserId> Matches = new();

    /// <summary>The player shown.</summary>
    public NetUserId? User => _state.User;

    public WGFactionLockWindow()
    {
        IoCManager.InjectDependencies(this);
        _admin = _entMan.System<AdminSystem>();
        Title = Loc.GetString("wg-faction-lock-panel-title");
        MinSize = new Vector2(420, 360);
        SetSize = new Vector2(600, 640);

        _search.PlaceHolder = Loc.GetString("wg-faction-lock-panel-search");
        _search.OnTextChanged += _ => Search();
        _search.OnTextEntered += args => Find(args.Text);
        _matchScroll = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, MinHeight = 60, MaxHeight = 190 };
        _matchScroll.AddChild(_matches);

        ClearAll.Text = Loc.GetString("wg-faction-lock-panel-clear-all");
        ClearAll.Warning = Loc.GetString("wg-faction-lock-panel-clear-all-warning");
        ClearAll.OnConfirmed += _ =>
        {
            if (_state.User is { } user)
                Change(new WGFactionLockClearAllMessage(user, _reason.Text));
        };
        var heading = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
        heading.AddChild(_name);
        heading.AddChild(ClearAll);

        _reason.PlaceHolder = Loc.GetString("wg-faction-lock-panel-reason");
        _reason.IsValid = text => text.Length <= WGFactionLockPanel.MaxReason;
        _rights.SetMessage(Loc.GetString("wg-faction-lock-panel-look-only"));

        var list = Stack(6);
        list.AddChild(_empty);
        list.AddChild(_characters);
        list.AddChild(new Label { Text = Loc.GetString("wg-faction-lock-panel-changes"), StyleClasses = { StyleBase.StyleClassLabelHeading }, Margin = new Thickness(0, 6, 0, 0) });
        list.AddChild(_changes);
        var scroll = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
        scroll.AddChild(list);

        _player.VerticalExpand = true;
        _player.Visible = false;
        _player.AddChild(heading);
        _player.AddChild(_place);
        _player.AddChild(_rights);
        _player.AddChild(_reason);
        _player.AddChild(scroll);

        var root = Stack(6);
        root.Margin = new Thickness(8, 6);
        root.VerticalExpand = true;
        root.AddChild(_search);
        root.AddChild(_matchScroll);
        root.AddChild(new PanelContainer { StyleClasses = { StyleBase.ClassLowDivider } });
        root.AddChild(_player);
        root.AddChild(_result);
        ContentsContainer.AddChild(root);
        ShowMatches();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _admin.PlayerListChanged += OnPlayersChanged;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _admin.PlayerListChanged -= OnPlayersChanged;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_askIn <= 0)
            return;

        _askIn -= args.DeltaSeconds;
        if (_askIn <= 0)
            OnMessage?.Invoke(new WGFactionLockSearchMessage(_search.Text.Trim()));
    }

    private void OnPlayersChanged(List<PlayerInfo> players)
    {
        if (_matchScroll.Visible)
            ShowMatches();
    }

    #region Search

    /// <summary>Searches as if it had been typed.</summary>
    public void SearchFor(string text)
    {
        _search.Text = text;
        Search();
    }

    private void Search()
    {
        _askIn = _search.Text.Trim().Length >= WGFactionLockPanel.MinSearch ? AskDelay : 0;
        ShowMatches();
    }

    /// <summary>Enter shows the one player the search leaves, or the account with exactly that name.</summary>
    private void Find(string text)
    {
        text = text.Trim();
        if (text.Length == 0)
            return;

        if (Matches.Count == 1)
        {
            Pick(Matches[0]);
            return;
        }

        _search.Text = string.Empty;
        _askIn = 0;
        OnMessage?.Invoke(new WGFactionLockFindMessage(text));
        ShowMatches();
    }

    private void Pick(NetUserId user)
    {
        _search.Text = string.Empty;
        _askIn = 0;
        OnMessage?.Invoke(new WGFactionLockSelectMessage(user));
        ShowMatches();
    }

    /// <summary>Takes the accounts the server found for a search.</summary>
    public void ShowFound(WGFactionLockFoundMessage found)
    {
        _found = found;
        ShowMatches();
    }

    /// <summary>
    /// Lists the players the search fits: those the staff list knows by character, username or job, then accounts the
    /// server found by username. Hidden while a player is shown and nothing is typed.
    /// </summary>
    private void ShowMatches()
    {
        var search = _search.Text.Trim();
        _matchScroll.Visible = search.Length > 0 || _state.User == null;
        _matches.RemoveAllChildren();
        Matches.Clear();
        if (!_matchScroll.Visible)
            return;

        var known = _admin.PlayerList
            .Where(info => search.Length == 0
                           || info.CharacterName.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                           || info.Username.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                           || info.StartingJob.Contains(search, StringComparison.CurrentCultureIgnoreCase))
            .OrderByDescending(info => info.Connected)
            .ThenBy(info => info.CharacterName.Length > 0 ? info.CharacterName : info.Username, StringComparer.CurrentCultureIgnoreCase)
            .Take(MaxMatches);
        foreach (var info in known)
        {
            var parts = new List<string> { info.CharacterName.Length > 0 ? $"{info.CharacterName} ({info.Username})" : info.Username };
            if (info.StartingJob.Length > 0)
                parts.Add(info.StartingJob);
            if (!info.Connected)
                parts.Add(Loc.GetString("wg-faction-lock-hint-offline"));
            AddMatch(info.SessionId, string.Join(" · ", parts));
        }

        if (_found is { } found && found.Text == search)
        {
            foreach (var account in found.Accounts)
            {
                if (!Matches.Contains(account.User))
                    AddMatch(account.User, $"{account.Username} · {Loc.GetString("wg-faction-lock-hint-offline")}");
            }
        }

        if (Matches.Count == 0)
        {
            var none = Note();
            none.SetMessage(Loc.GetString("wg-faction-lock-panel-no-match"));
            _matches.AddChild(none);
        }
    }

    private void AddMatch(NetUserId user, string text)
    {
        Matches.Add(user);
        var button = new Button { Text = text, ToolTip = text, TextAlign = Label.AlignMode.Left, ClipText = true, HorizontalExpand = true };
        button.AddStyleClass(StyleBase.ButtonSquare);
        button.OnPressed += _ => Pick(user);
        _matches.AddChild(button);
    }

    #endregion

    /// <summary>Shows what the server sent. Rows stay, so a faction picked but not set yet does too.</summary>
    public void UpdateState(WGFactionLockEuiState state)
    {
        var other = _state.User != state.User;
        _state = state;
        if (other)
        {
            ClearAll.Disarm();
            _reason.Text = string.Empty;
            _rows.Clear();
            _characters.RemoveAllChildren();
        }

        if (_matchScroll.Visible != (_search.Text.Trim().Length > 0 || state.User == null))
            ShowMatches();

        _player.Visible = state.User != null;
        _name.Text = state.Username;
        _place.SetMessage(Loc.GetString($"wg-faction-lock-panel-place-{state.Place.ToString().ToLowerInvariant()}"));
        _rights.Visible = !state.CanChange;
        _reason.Visible = state.CanChange;
        ClearAll.Visible = state.CanChange;
        ClearAll.Disabled = state.Characters?.Any(character => character.Faction != null) != true;

        ShowCharacters(state);
        ShowChanges(state.Changes);

        var skin = WolfgateSkins.Get(_cfg.GetCVar(WolfgateCVars.UiStyle));
        _result.Visible = state.Result.Length > 0;
        _result.SetMessage(FormattedMessage.FromUnformatted(state.Result), state.ResultError ? skin.Danger : skin.Text);
    }

    private void ShowCharacters(WGFactionLockEuiState state)
    {
        var characters = state.Characters;
        _empty.Visible = characters is not { Count: > 0 };
        _empty.SetMessage(Loc.GetString(characters == null ? "wg-faction-lock-panel-loading" : "wg-faction-lock-panel-no-characters"));
        if (characters == null)
            return;

        if (!Rows.Select(row => row.Character.ProfileId).SequenceEqual(characters.Select(character => character.ProfileId)))
        {
            _characters.RemoveAllChildren();
            foreach (var gone in _rows.Keys.Where(id => characters.All(character => character.ProfileId != id)).ToList())
            {
                _rows.Remove(gone);
            }

            foreach (var character in characters)
            {
                if (!_rows.TryGetValue(character.ProfileId, out var row))
                {
                    row = new WGFactionLockRow(_proto, character);
                    row.OnChange += SetLock;
                    _rows[character.ProfileId] = row;
                }

                _characters.AddChild(row);
            }
        }

        foreach (var character in characters)
        {
            _rows[character.ProfileId].Update(character, state.ActiveSlot == character.Slot ? state.Place : null, state.CanChange);
        }
    }

    private void ShowChanges(List<WGFactionLockChange> changes)
    {
        _changes.RemoveAllChildren();
        foreach (var change in changes)
        {
            var line = Note();
            line.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("wg-faction-lock-panel-change",
                ("when", change.When.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
                ("text", change.Text))));
            _changes.AddChild(line);
        }

        if (changes.Count > 0)
            return;

        var none = Note();
        none.SetMessage(Loc.GetString("wg-faction-lock-panel-no-changes"));
        _changes.AddChild(none);
    }

    private void SetLock(WGFactionLockCharacter character, string? faction)
    {
        if (_state.User is { } user)
            Change(new WGFactionLockSetMessage(user, character.Slot, character.ProfileId, character.Faction, faction, _reason.Text));
    }

    /// <summary>Sends a change. The reason was for this one, so the field is emptied.</summary>
    private void Change(EuiMessageBase message)
    {
        OnMessage?.Invoke(message);
        _reason.Text = string.Empty;
    }

    private static BoxContainer Stack(int separation)
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = separation, HorizontalExpand = true };
    }

    /// <summary>Secondary text that wraps.</summary>
    public static RichTextLabel Note()
    {
        return new RichTextLabel { HorizontalExpand = true, StyleClasses = { StyleBase.StyleClassLabelSubText } };
    }
}
