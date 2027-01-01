using System.Linq;
using System.Numerics;
using System.Text;
using Content.Shared._WG.Contracts;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Contracts.Admin;

/// <summary>The admin contracts window: character standing, favours and stories; board offers; sector events.</summary>
[UsedImplicitly]
public sealed partial class WGContractAdminWindow : DefaultWindow
{
    [Dependency] private IEntityManager _entities = default!;

    private readonly WGContractAdminClientSystem _system;
    private readonly Label _status = new() { ClipText = true };
    private readonly TabContainer _tabs = new() { VerticalExpand = true };

    private readonly Dictionary<string, WGContractAdminContractor> _contractors = new();
    private readonly List<WGContractAdminTemplate> _templates = new();
    private WGContractAdminState? _last;

    // Characters tab.
    private readonly LineEdit _characterSearch = new() { HorizontalExpand = true };
    private readonly BoxContainer _characterList = Column(2);
    private readonly Label _characterHeader = new() { ClipText = true, StyleClasses = { "LabelHeading" } };
    private readonly Label _characterLive = new() { ClipText = true, FontColorOverride = Color.FromHex("#a0a8b8") };
    private readonly OptionButton _contractor = new() { HorizontalExpand = true, MinWidth = 220 };
    private readonly LineEdit _points = new() { MinWidth = 80, PlaceHolder = "0" };
    private readonly LineEdit _favours = new() { MinWidth = 50, PlaceHolder = "0" };
    private readonly OptionButton _story = new() { HorizontalExpand = true, MinWidth = 220 };
    private readonly LineEdit _chapters = new() { MinWidth = 50, PlaceHolder = "0" };
    // Both separations alike: the engine's grid swaps unequal ones when it lays out. Cells space the columns.
    private readonly GridContainer _standingTable = new() { Columns = 5, HSeparationOverride = 2, VSeparationOverride = 2 };
    private readonly BoxContainer _storyTable = Column(2);
    private readonly List<string> _contractorIds = new();
    private readonly List<string> _storyIds = new();
    private (Guid User, string Character)? _selected;
    private readonly BoxContainer _tables = Column(6);
    private readonly LineEdit _lookUpPlayer = new() { HorizontalExpand = true };
    private readonly LineEdit _lookUpCharacter = new() { HorizontalExpand = true };
    private readonly Button _forget = new() { Visible = false };
    private string? _charactersShown;
    private string? _detailShown;

    // Board tab.
    private readonly LineEdit _customTitle = new() { HorizontalExpand = true };
    private readonly LineEdit _customBriefing = new() { HorizontalExpand = true };
    private readonly LineEdit _customPay = new() { MinWidth = 90 };
    private readonly LineEdit _customMinutes = new() { MinWidth = 80 };
    private readonly LineEdit _customCopies = new() { MinWidth = 50, Text = "1" };
    private readonly LineEdit _templateSearch = new() { HorizontalExpand = true };
    private readonly CheckBox _reserve = new();
    private readonly BoxContainer _templateList = Column(2);
    private readonly BoxContainer _offerList = Column(2);
    private readonly Label _shift = new() { ClipText = true, HorizontalExpand = true };
    private readonly OptionButton _shiftContractor = new() { MinWidth = 220 };
    private string? _offersShown;

    // Sector events tab.
    private readonly LineEdit _sectorChapter = new() { MinWidth = 50, Text = "1" };
    private readonly BoxContainer _sectorList = Column(8);
    private string? _sectorShown;

    public WGContractAdminWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Text("title");
        var screen = UserInterfaceManager.RootControl.Size - new Vector2(24, 24);
        MinSize = Vector2.Min(new Vector2(780, 480), screen);
        SetSize = Vector2.Max(MinSize, Vector2.Min(new Vector2(1000, 660), screen));
        _system = _entities.System<WGContractAdminClientSystem>();
        _system.Track(this);

        var tabs = _tabs;
        tabs.AddChild(CharactersTab());
        tabs.AddChild(BoardTab());
        tabs.AddChild(SectorTab());
        TabContainer.SetTabTitle(tabs.GetChild(0), Text("tab-characters"));
        TabContainer.SetTabTitle(tabs.GetChild(1), Text("tab-board"));
        TabContainer.SetTabTitle(tabs.GetChild(2), Text("tab-sector"));

        var body = Column(6);
        body.AddChild(tabs);
        body.AddChild(_status);
        Contents.AddChild(body);

        _system.Received += Receive;
        OnClose += () => _system.Received -= Receive;
        _system.Send(new WGContractAdminRequest { Action = WGContractAdminAction.Refresh, Value = 1 });
    }

    /// <summary>Shows one of the tabs: characters, board or sector events.</summary>
    public void ShowTab(int tab) => _tabs.CurrentTab = tab;

    private Control CharactersTab()
    {
        _characterSearch.PlaceHolder = Text("search-characters");
        _characterSearch.OnTextChanged += _ => RedrawCharacters(true);

        var left = Column(6);
        left.MinWidth = 240;
        left.MaxWidth = 280;
        left.AddChild(_characterSearch);
        left.AddChild(new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _characterList } });
        _lookUpPlayer.PlaceHolder = Text("lookup-player");
        _lookUpCharacter.PlaceHolder = Text("lookup-character");
        left.AddChild(new Label { Text = Text("lookup"), FontColorOverride = Color.FromHex("#a0a8b8") });
        left.AddChild(_lookUpPlayer);
        left.AddChild(_lookUpCharacter);
        left.AddChild(Button("lookup-button", () => _system.Send(new WGContractAdminRequest
        {
            Action = WGContractAdminAction.LookUp, Prototype = _lookUpPlayer.Text, Character = _lookUpCharacter.Text,
        })));

        var right = Column(6);
        right.HorizontalExpand = true;
        _characterHeader.HorizontalExpand = true;
        _forget.Text = Text("forget");
        _forget.OnPressed += _ =>
        {
            if (Selected() is { } away)
                _system.Send(new WGContractAdminRequest { Action = WGContractAdminAction.Forget, User = away.User, Character = away.Character });
            _selected = null;
            RedrawCharacters(true);
            RedrawDetail();
        };
        right.AddChild(Row(_characterHeader, _forget));
        right.AddChild(_characterLive);
        right.AddChild(Row(Label("contractor"), _contractor, _points, Button("set", () => SendCharacter(WGContractAdminAction.SetStanding, _points)),
            Button("add", () => SendCharacter(WGContractAdminAction.AddStanding, _points))));
        right.AddChild(Row(Label("favours"), _favours, Button("set-favours", () => SendCharacter(WGContractAdminAction.SetFavours, _favours))));
        right.AddChild(Row(Label("story"), _story, _chapters, Button("set-chapters", () => SendCharacter(WGContractAdminAction.SetStory, _chapters))));
        right.AddChild(Note("story-hint"));

        _tables.AddChild(Heading("standing"));
        _tables.AddChild(_standingTable);
        _tables.AddChild(Heading("stories"));
        _tables.AddChild(_storyTable);
        _tables.Visible = false;
        right.AddChild(new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _tables } });

        _contractor.OnItemSelected += args => _contractor.SelectId(args.Id);
        _story.OnItemSelected += args => _story.SelectId(args.Id);
        return Split(left, right);
    }

    private Control BoardTab()
    {
        _customTitle.PlaceHolder = Text("custom-title");
        _customBriefing.PlaceHolder = Text("custom-briefing");
        _customPay.PlaceHolder = Text("custom-pay");
        _customMinutes.PlaceHolder = Text("custom-minutes");
        _templateSearch.PlaceHolder = Text("search-templates");
        _templateSearch.OnTextChanged += _ => RedrawTemplates();
        _reserve.Text = Text("reserve");

        var left = Column(6);
        left.HorizontalExpand = true;
        left.AddChild(Heading("templates"));
        left.AddChild(_templateSearch);
        left.AddChild(_reserve);
        left.AddChild(new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _templateList } });

        var right = Column(6);
        right.HorizontalExpand = true;
        right.AddChild(Heading("on-board"));
        right.AddChild(new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _offerList } });

        _shiftContractor.OnItemSelected += args => _shiftContractor.SelectId(args.Id);
        var box = Column(6);
        box.AddChild(Heading("custom"));
        box.AddChild(Note("custom-help"));
        box.AddChild(Row(_customTitle));
        box.AddChild(Row(_customBriefing));
        box.AddChild(Row(Label("custom-pay"), _customPay, Label("custom-minutes"), _customMinutes, Label("custom-copies"), _customCopies,
            Button("custom-clear", ClearCustom)));
        box.AddChild(Split(left, right));
        box.AddChild(Heading("shift"));
        box.AddChild(_shift);
        box.AddChild(Row(_shiftContractor, Button("short-handed", () => SendShift(WGContractAdminAction.ShortHanded)),
            Button("sale-day", () => SendShift(WGContractAdminAction.SaleDay))));
        box.Margin = new Thickness(4);
        return box;
    }

    private Control SectorTab()
    {
        var box = Column(8);
        box.Margin = new Thickness(4);
        box.AddChild(Note("sector-help"));
        box.AddChild(Row(Label("start-at"), _sectorChapter));
        box.AddChild(new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _sectorList } });
        return box;
    }

    private void Receive(WGContractAdminState state)
    {
        if (state.Contractors.Count > 0)
        {
            // Another window opening sends the lists again: keep the contractors picked here.
            var picked = PickedContractor(_contractor);
            var shiftPicked = PickedContractor(_shiftContractor);
            _contractors.Clear();
            _contractorIds.Clear();
            _contractor.Clear();
            _shiftContractor.Clear();
            foreach (var contractor in state.Contractors.OrderBy(c => c.Name))
            {
                _contractors[contractor.Id] = contractor;
                _contractor.AddItem(contractor.Name, _contractorIds.Count);
                _shiftContractor.AddItem(contractor.Name, _contractorIds.Count);
                _contractorIds.Add(contractor.Id);
            }

            if (picked != null && _contractorIds.IndexOf(picked) is >= 0 and var index)
                _contractor.SelectId(index);
            if (shiftPicked != null && _contractorIds.IndexOf(shiftPicked) is >= 0 and var shiftIndex)
                _shiftContractor.SelectId(shiftIndex);
        }

        if (state.Templates.Count > 0)
        {
            _templates.Clear();
            _templates.AddRange(state.Templates);
            RedrawTemplates();
        }

        if (_storyIds.Count == 0 && state.Stories.Count > 0)
        {
            foreach (var story in state.Stories.Where(s => !s.Sector))
            {
                _story.AddItem(story.Admin ? Text("story-admin", ("name", story.Name)) : story.Name, _storyIds.Count);
                _storyIds.Add(story.Id);
            }
        }

        if (state.Message.Length > 0)
            _status.Text = state.Message;

        _last = state;
        RedrawCharacters(false);
        RedrawDetail();
        RedrawOffers();
        RedrawSector();
        _shift.Text = Text("shift-now", ("short", ContractorName(state.ShortHanded)), ("sale", ContractorName(state.SaleDay)));
    }

    /// <summary>The contractor id a contractor list has picked, if it has one.</summary>
    private string? PickedContractor(OptionButton list)
    {
        return list.ItemCount > 0 && list.SelectedId >= 0 && list.SelectedId < _contractorIds.Count ? _contractorIds[list.SelectedId] : null;
    }

    private string ContractorName(string? contractor)
    {
        return contractor == null ? Text("none") : _contractors.TryGetValue(contractor, out var known) ? known.Name : contractor;
    }

    private void RedrawCharacters(bool force)
    {
        if (_last == null)
            return;

        var search = _characterSearch.Text.Trim();
        var shown = _last.Characters.Where(c => search.Length == 0
                                                || c.Character.Contains(search, StringComparison.OrdinalIgnoreCase)
                                                || c.Player.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
        var signature = string.Join("|", shown.Select(c => $"{c.User}/{c.Character}/{c.Online}")) + $"#{_selected}";
        if (!force && signature == _charactersShown)
            return;

        _charactersShown = signature;
        _characterList.RemoveAllChildren();
        if (shown.Count == 0)
            _characterList.AddChild(new Label { Text = Text("no-characters") });

        foreach (var character in shown)
        {
            var key = (character.User, character.Character);
            var button = new Button
            {
                Text = Text(character.Online ? "character-entry" : "character-entry-away", ("character", character.Character),
                    ("player", character.Player)),
                ClipText = true,
                ToggleMode = true,
                Pressed = _selected == key,
            };
            button.OnPressed += _ =>
            {
                _selected = key;
                RedrawCharacters(true);
                _detailShown = null;
                RedrawDetail();
            };
            _characterList.AddChild(button);
        }
    }

    private void RedrawDetail()
    {
        var character = Selected();
        var signature = new StringBuilder();
        if (character != null)
        {
            signature.Append($"{character.Character}/{character.Online}/{character.Loaded}/{character.Owed}/{string.Join(",", character.Live)}");
            foreach (var standing in character.Standing)
            {
                signature.Append($"|{standing.Contractor}:{standing.Points}:{standing.Favours}:{standing.Streak}");
            }

            foreach (var (story, done) in character.Stories)
            {
                signature.Append($"|{story}={done}");
            }
        }

        if (signature.ToString() == _detailShown && character != null)
            return;

        _detailShown = signature.ToString();
        _standingTable.RemoveAllChildren();
        _storyTable.RemoveAllChildren();
        _tables.Visible = character != null;
        _forget.Visible = character is { Online: false };
        if (character == null)
        {
            _characterHeader.Text = Text("pick");
            _characterLive.Text = string.Empty;
            return;
        }

        _characterHeader.Text = Text(!character.Online ? "header-away" : character.Loaded ? "header" : "header-loading",
            ("character", character.Character), ("player", character.Player), ("owed", character.Owed));
        _characterLive.Text = character.Live.Count == 0
            ? Text("live-none")
            : Text("live", ("contracts", string.Join("; ", character.Live)));

        foreach (var key in new[] { "col-contractor", "col-points", "col-rank", "col-favours", "col-streak" })
        {
            StandingCell(Text(key), Color.FromHex("#a0a8b8"));
        }

        if (character.Standing.Count == 0)
            StandingCell(Text("standing-none"));

        foreach (var standing in character.Standing.OrderByDescending(s => s.Points))
        {
            var contractor = _contractors.GetValueOrDefault(standing.Contractor);
            StandingCell(contractor?.Name ?? standing.Contractor, contractor?.Color);
            StandingCell(standing.Points.ToString());
            StandingCell(standing.Rank);
            StandingCell(standing.Favours.ToString());
            StandingCell(standing.Streak.ToString());
        }

        if (character.Stories.Count == 0)
            _storyTable.AddChild(new Label { Text = Text("stories-none") });

        foreach (var (id, done) in character.Stories.OrderBy(s => s.Key))
        {
            var story = _last?.Stories.FirstOrDefault(s => s.Id == id);
            _storyTable.AddChild(new Label
            {
                Text = Text("story-entry", ("name", story?.Name ?? id), ("done", done), ("count", story?.Chapters ?? 0)),
            });
        }
    }

    private void StandingCell(string text, Color? colour = null)
    {
        _standingTable.AddChild(new Label { Text = text, FontColorOverride = colour, Margin = new Thickness(0, 0, 14, 0) });
    }

    private void RedrawTemplates()
    {
        _templateList.RemoveAllChildren();
        var search = _templateSearch.Text.Trim();
        var shown = 0;
        foreach (var template in _templates)
        {
            var contractor = _contractors.GetValueOrDefault(template.Contractor);
            if (search.Length > 0 && !template.Id.Contains(search, StringComparison.OrdinalIgnoreCase)
                                  && !template.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
                                  && !template.Kind.Contains(search, StringComparison.OrdinalIgnoreCase)
                                  && !(contractor?.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false))
                continue;

            // The list stays quick to draw: a search narrows it past the first hundred.
            if (++shown > 100)
            {
                _templateList.AddChild(new Label { Text = Text("more-templates"), FontColorOverride = Color.FromHex("#a0a8b8") });
                break;
            }

            var label = new Label
            {
                Text = Text("template-entry", ("tier", template.Tier), ("title", template.Title), ("kind", template.Kind)),
                ClipText = true,
                HorizontalExpand = true,
                ToolTip = $"{template.Id}\n{contractor?.Name}",
            };
            var post = new Button { Text = Text("post") };
            var id = template.Id;
            post.OnPressed += _ => SendPost(id);
            var row = Row(new PanelContainer
            {
                MinSize = new Vector2(4, 16),
                PanelOverride = new Robust.Client.Graphics.StyleBoxFlat { BackgroundColor = contractor?.Color ?? Color.Gray },
                VerticalAlignment = VAlignment.Center,
            }, label, post);
            _templateList.AddChild(row);
        }
    }

    private void RedrawOffers()
    {
        if (_last == null)
            return;

        var signature = string.Join("|", _last.Offers.Select(o => $"{o.Id}:{o.Status}:{o.Holder}"));
        if (signature == _offersShown)
            return;

        _offersShown = signature;
        _offerList.RemoveAllChildren();
        if (_last.Offers.Count == 0)
            _offerList.AddChild(new Label { Text = Text("board-empty") });

        foreach (var offer in _last.Offers)
        {
            var label = new Label
            {
                Text = Text(offer.Holder.Length > 0 ? "offer-entry-held" : "offer-entry", ("id", offer.Id),
                    ("status", Loc.GetString($"wg-contract-status-{offer.Status.ToLowerInvariant()}")),
                    ("title", offer.Title), ("reward", offer.Reward), ("holder", offer.Holder)),
                ClipText = true,
                HorizontalExpand = true,
                ToolTip = offer.Title,
                FontColorOverride = _contractors.GetValueOrDefault(offer.Contractor)?.Color,
            };
            var row = Row(label);
            if (offer.Status == nameof(WGContractStatus.Offered))
            {
                var id = offer.Id;
                row.AddChild(Button("withdraw", () => _system.Send(new WGContractAdminRequest { Action = WGContractAdminAction.Withdraw, Value = id })));
            }

            _offerList.AddChild(row);
        }
    }

    private void RedrawSector()
    {
        if (_last == null)
            return;

        var sector = _last.Stories.Where(s => s.Sector).ToList();
        var signature = string.Join("|", sector.Select(s => $"{s.Id}:{s.Running}:{s.Chapter}:{s.Done}:{s.Participants}"));
        if (signature == _sectorShown)
            return;

        _sectorShown = signature;
        _sectorList.RemoveAllChildren();
        if (sector.Count == 0)
            _sectorList.AddChild(new Label { Text = Text("sector-none") });

        foreach (var story in sector)
        {
            var contractor = _contractors.GetValueOrDefault(story.Contractor);
            var column = Column(2);
            column.HorizontalExpand = true;
            column.AddChild(new Label { Text = story.Name, StyleClasses = { "LabelHeading" }, FontColorOverride = contractor?.Color });
            column.AddChild(new Label
            {
                Text = story.Running
                    ? Text("sector-running", ("chapter", story.Chapter + 1), ("count", story.Chapters), ("done", story.Done),
                        ("needed", story.Needed), ("people", story.Participants))
                    : Text("sector-idle", ("count", story.Chapters), ("contractor", contractor?.Name ?? story.Contractor)),
                ClipText = true,
            });

            var id = story.Id;
            var row = Row(column);
            if (story.Running)
            {
                row.AddChild(Button("advance", () => SendSector(WGContractAdminAction.AdvanceSector, id)));
                row.AddChild(Button("stop", () => SendSector(WGContractAdminAction.StopSector, id)));
            }
            else
                row.AddChild(Button("start", () => SendSector(WGContractAdminAction.StartSector, id)));

            _sectorList.AddChild(row);
        }
    }

    private WGContractAdminCharacter? Selected()
    {
        return _selected is { } key ? _last?.Characters.FirstOrDefault(c => c.User == key.User && c.Character == key.Character) : null;
    }

    private void SendCharacter(WGContractAdminAction action, LineEdit value)
    {
        if (Selected() is not { } character)
        {
            _status.Text = Text("pick-character");
            return;
        }

        if (!int.TryParse(value.Text.Trim(), out var number))
        {
            _status.Text = Text("bad-number");
            return;
        }

        var request = new WGContractAdminRequest
        {
            Action = action,
            User = character.User,
            Character = character.Character,
            Value = number,
        };
        if (action == WGContractAdminAction.SetStory)
        {
            if (_story.SelectedId < 0 || _story.SelectedId >= _storyIds.Count)
                return;

            request.Prototype = _storyIds[_story.SelectedId];
        }
        else
        {
            if (_contractor.SelectedId < 0 || _contractor.SelectedId >= _contractorIds.Count)
                return;

            request.Contractor = _contractorIds[_contractor.SelectedId];
        }

        _system.Send(request);
    }

    private void SendPost(string template)
    {
        var request = new WGContractAdminRequest
        {
            Action = WGContractAdminAction.Post,
            Prototype = template,
            Title = _customTitle.Text,
            Briefing = _customBriefing.Text,
            Reward = int.TryParse(_customPay.Text.Trim(), out var pay) ? Math.Max(0, pay) : 0,
            Minutes = int.TryParse(_customMinutes.Text.Trim(), out var minutes) ? Math.Max(0, minutes) : 0,
            Copies = int.TryParse(_customCopies.Text.Trim(), out var copies) ? Math.Clamp(copies, 1, 10) : 1,
        };
        if (_reserve.Pressed)
        {
            if (Selected() is not { } character)
            {
                _status.Text = Text("pick-character");
                return;
            }

            request.User = character.User;
            request.Character = character.Character;
        }

        _system.Send(request);
    }

    private void ClearCustom()
    {
        _customTitle.Text = string.Empty;
        _customBriefing.Text = string.Empty;
        _customPay.Text = string.Empty;
        _customMinutes.Text = string.Empty;
        _customCopies.Text = "1";
    }

    private void SendShift(WGContractAdminAction action)
    {
        if (_shiftContractor.SelectedId < 0 || _shiftContractor.SelectedId >= _contractorIds.Count)
            return;

        _system.Send(new WGContractAdminRequest { Action = action, Prototype = _contractorIds[_shiftContractor.SelectedId] });
    }

    private void SendSector(WGContractAdminAction action, string story)
    {
        var chapter = int.TryParse(_sectorChapter.Text.Trim(), out var asked) ? Math.Max(0, asked - 1) : 0;
        _system.Send(new WGContractAdminRequest { Action = action, Prototype = story, Value = chapter });
    }

    private static string Text(string key, params (string, object)[] args)
    {
        return Loc.GetString($"wg-contract-admin-{key}", args);
    }

    private static BoxContainer Column(int separation)
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = separation };
    }

    private static BoxContainer Row(params Control[] controls)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
        foreach (var control in controls)
        {
            row.AddChild(control);
        }

        return row;
    }

    private static BoxContainer Split(Control left, Control right)
    {
        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 12,
            VerticalExpand = true,
            Margin = new Thickness(4),
            Children = { left, right },
        };
    }

    /// <summary>A note in muted text that wraps to the window's width.</summary>
    private static RichTextLabel Note(string key)
    {
        var note = new RichTextLabel { HorizontalExpand = true };
        note.SetMessage(FormattedMessage.FromUnformatted(Text(key)), Color.FromHex("#a0a8b8"));
        return note;
    }

    private static Label Label(string key)
    {
        return new Label { Text = Text(key), MinWidth = 70 };
    }

    private static Label Heading(string key)
    {
        return new Label { Text = Text(key), StyleClasses = { "LabelHeading" } };
    }

    private static Button Button(string key, Action pressed)
    {
        var button = new Button { Text = Text(key) };
        button.OnPressed += _ => pressed();
        return button;
    }
}
