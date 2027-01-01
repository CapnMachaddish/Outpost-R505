using System.Linq;
using Content.Client.Administration.UI;
using Content.Shared._WG.CaseFiles;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Client._WG.CaseFiles;

/// <summary>
/// A case file side panel: pick or start a file, read and prune its entries, add notes, open past rounds' files, and,
/// beside a ticket, paste picked entries into it as evidence.
/// </summary>
public sealed partial class WGCaseFilePanel : BoxContainer
{
    [Dependency] private IEntityManager _entities = default!;

    private static readonly Color EntryColor = Color.FromHex("#1d1d25");
    private static readonly Color NoteColor = Color.FromHex("#26261c");

    private readonly WGCaseFileClientSystem _files;
    private readonly bool _ticketMode;
    private readonly Dictionary<Button, ConfirmationData> _confirmations = new();
    private readonly List<(int Round, int Id)> _pickerKeys = new();
    private readonly HashSet<int> _picked = new();

    private readonly OptionButton _picker;
    private readonly BoxContainer _archiveRow;
    private readonly OptionButton _archivePicker;
    private readonly LineEdit _title;
    private readonly Label _info;
    private readonly Label _empty;
    private readonly BoxContainer _entries;
    private readonly BoxContainer _noteRow;
    private readonly LineEdit _note;
    private readonly BoxContainer _pasteRow;
    private readonly Button _paste;
    private readonly Button _pickAll;
    private readonly Button _delete;

    private (int Round, int Id)? _shown;
    private NetUserId? _ticketPlayer;
    private int? _ticketNumber;
    private string? _ticketName;

    /// <param name="ticketMode">Beside a ticket: entries can be pasted into it and new files are opened for it.</param>
    public WGCaseFilePanel(bool ticketMode)
    {
        IoCManager.InjectDependencies(this);
        _files = _entities.System<WGCaseFileClientSystem>();
        _ticketMode = ticketMode;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;
        MinWidth = 300;

        var header = new BoxContainer { Orientation = LayoutOrientation.Horizontal };
        header.AddChild(new Label { Text = Loc.GetString("wg-case-panel-title"), StyleClasses = { "LabelHeading" }, HorizontalExpand = true });
        var create = new Button { Text = Loc.GetString("wg-case-new"), ToolTip = Loc.GetString("wg-case-new-tooltip"), StyleClasses = { "OpenRight" } };
        create.OnPressed += _ => Create();
        var archive = new Button { Text = Loc.GetString("wg-case-archive"), ToolTip = Loc.GetString("wg-case-archive-tooltip"), ToggleMode = true, StyleClasses = { "OpenLeft" } };
        header.AddChild(create);
        header.AddChild(archive);
        AddChild(header);

        _archivePicker = new OptionButton { HorizontalExpand = true, StyleClasses = { "OpenRight" } };
        var openArchive = new Button { Text = Loc.GetString("wg-case-archive-open"), StyleClasses = { "OpenLeft" } };
        openArchive.OnPressed += _ =>
        {
            if (_archivePicker.SelectedId > 0)
                _files.OpenArchive(_archivePicker.SelectedId);
        };
        _archivePicker.OnItemSelected += args => _archivePicker.SelectId(args.Id);
        _archiveRow = new BoxContainer { Orientation = LayoutOrientation.Horizontal, Visible = false, Children = { _archivePicker, openArchive } };
        AddChild(_archiveRow);
        archive.OnToggled += args =>
        {
            _archiveRow.Visible = args.Pressed;
            if (args.Pressed)
                _files.RequestArchiveList();
        };

        _picker = new OptionButton { HorizontalExpand = true };
        _picker.OnItemSelected += args =>
        {
            _picker.SelectId(args.Id);
            _files.Open(args.Id >= 0 && args.Id < _pickerKeys.Count ? _pickerKeys[args.Id] : null);
        };
        AddChild(_picker);

        _title = new LineEdit { HorizontalExpand = true, PlaceHolder = Loc.GetString("wg-case-title-placeholder"), ToolTip = Loc.GetString("wg-case-title-tooltip") };
        _title.OnTextEntered += args =>
        {
            if (_files.Get(_shown) is { Archived: false } file && args.Text.Trim().Length > 0)
                _files.Rename(file.Id, args.Text);
        };
        AddChild(_title);

        _info = new Label { StyleClasses = { "LabelSubText" }, ClipText = true, MouseFilter = MouseFilterMode.Stop };
        AddChild(_info);

        _empty = new Label { StyleClasses = { "LabelSubText" } };
        AddChild(_empty);

        _entries = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true, SeparationOverride = 4 };
        AddChild(new ScrollContainer
        {
            VerticalExpand = true,
            HScrollEnabled = false,
            ReserveScrollbarSpace = true,
            Children = { _entries },
        });

        _note = new LineEdit { HorizontalExpand = true, PlaceHolder = Loc.GetString("wg-case-note-placeholder") };
        _note.OnTextEntered += _ => AddNote();
        var addNote = new Button { Text = Loc.GetString("wg-case-note-add"), StyleClasses = { "OpenLeft" } };
        addNote.OnPressed += _ => AddNote();
        _noteRow = new BoxContainer { Orientation = LayoutOrientation.Horizontal, Children = { _note, addNote } };
        AddChild(_noteRow);

        _pickAll = new Button { Text = Loc.GetString("wg-case-pick-all"), StyleClasses = { "OpenRight" } };
        _pickAll.OnPressed += _ => PickAll();
        _paste = new Button { Text = Loc.GetString("wg-case-paste"), ToolTip = Loc.GetString("wg-case-paste-tooltip"), HorizontalExpand = true, ClipText = true, StyleClasses = { "OpenLeft" } };
        _paste.OnPressed += _ => Paste();
        _pasteRow = new BoxContainer { Orientation = LayoutOrientation.Horizontal, Visible = ticketMode, Children = { _pickAll, _paste } };
        AddChild(_pasteRow);

        _delete = new Button { Text = Loc.GetString("wg-case-delete"), ToolTip = Loc.GetString("wg-case-delete-tooltip"), StyleClasses = { "Caution" } };
        _delete.OnPressed += _ =>
        {
            if (AdminUIHelpers.TryConfirm(_delete, _confirmations) && _files.Get(_shown) is { Archived: false } file)
                _files.Delete(file.Id);
        };
        AddChild(_delete);

        Rebuild();
    }

    /// <summary>The ticket beside the panel; a file opened for it is shown when the ticket changes.</summary>
    public void SetTicket(NetUserId? player, int? number, string? name)
    {
        var changed = number != _ticketNumber;
        _ticketPlayer = player;
        _ticketNumber = number;
        _ticketName = name;

        if (changed && number is > 0 && _files.Cases.FirstOrDefault(c => !c.Archived && c.TicketNumber == number) is { } linked)
            _files.Open((linked.RoundId, linked.Id));
        else
            UpdatePaste();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _files.Changed += Rebuild;
        _files.Watch();
        Rebuild();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _files.Changed -= Rebuild;
        _files.Unwatch();
    }

    private void Create()
    {
        var title = _ticketMode && _ticketNumber is > 0
            ? Loc.GetString("wg-case-ticket-title", ("number", _ticketNumber.Value), ("name", _ticketName ?? string.Empty))
            : string.Empty;
        _files.Create(title, _ticketMode ? _ticketNumber : null);
    }

    private void AddNote()
    {
        var text = _note.Text.Trim();
        if (text.Length == 0)
            return;

        if (_files.AddToActive(new List<WGCaseEntry> { new() { Kind = WGCaseEntryKind.Note, Text = text } }))
            _note.Clear();
    }

    private void PickAll()
    {
        if (_files.Get(_shown) is not { } file)
            return;

        // Picks every entry, or none when all are already picked.
        if (_picked.Count == file.Entries.Count)
            _picked.Clear();
        else
            _picked.UnionWith(file.Entries.Select(e => e.Id));
        Rebuild();
    }

    private void Paste()
    {
        if (_files.Get(_shown) is not { } file || _ticketPlayer is not { } player || _picked.Count == 0)
            return;

        _files.Paste(file, file.Entries.Where(e => _picked.Contains(e.Id)).Select(e => e.Id).ToList(), player);
        _picked.Clear();
        Rebuild();
    }

    private void Rebuild()
    {
        if (_files.Active != _shown)
        {
            _shown = _files.Active;
            _picked.Clear();
        }

        BuildPicker();
        BuildArchivePicker();

        var file = _files.Get(_shown);
        var live = file is { Archived: false };
        _title.Visible = file != null;
        _title.Editable = live;
        if (file != null && !_title.HasKeyboardFocus())
            _title.Text = file.Title;

        _info.Visible = file != null;
        if (file != null)
        {
            var info = Loc.GetString("wg-case-info",
                ("owner", file.Owner),
                ("count", file.Entries.Count),
                ("round", file.RoundId),
                ("ticket", file.TicketNumber ?? 0),
                ("archived", file.Archived));
            _info.Text = info;
            _info.ToolTip = info;
        }

        _noteRow.Visible = live;
        _delete.Visible = live;

        _entries.RemoveAllChildren();
        _empty.Visible = file == null || file.Entries.Count == 0;
        _empty.Text = Loc.GetString(file == null
            ? _files.Cases.Any() ? "wg-case-none-open" : "wg-case-none"
            : live ? "wg-case-empty" : "wg-case-empty-archived");

        if (file != null)
        {
            _picked.IntersectWith(file.Entries.Select(e => e.Id));
            foreach (var entry in file.Entries)
            {
                _entries.AddChild(EntryControl(file, entry, live));
            }
        }

        UpdatePaste();
    }

    private void UpdatePaste()
    {
        var file = _files.Get(_shown);
        _pasteRow.Visible = _ticketMode && file != null;
        _pickAll.Disabled = file == null || file.Entries.Count == 0;
        _paste.Disabled = _ticketPlayer == null || _picked.Count == 0;
        _paste.Text = Loc.GetString("wg-case-paste", ("count", _picked.Count));
    }

    private void BuildPicker()
    {
        _picker.Clear();
        _pickerKeys.Clear();
        _picker.AddItem(Loc.GetString("wg-case-pick"), -1);

        // This round's files, newest first, then any past rounds' that were opened.
        var ordered = _files.Cases
            .OrderBy(c => c.Archived)
            .ThenByDescending(c => c.RoundId)
            .ThenByDescending(c => c.Id);
        foreach (var file in ordered)
        {
            var label = Loc.GetString(file.Archived ? "wg-case-pick-archived" : "wg-case-pick-live",
                // The picker doesn't clip, so a long title is cut here to keep the column its width.
                ("title", file.Title.Length > 36 ? file.Title[..35] + "…" : file.Title),
                ("count", file.Entries.Count),
                ("round", file.RoundId));
            _picker.AddItem(label, _pickerKeys.Count);
            _pickerKeys.Add((file.RoundId, file.Id));
        }

        var index = _shown is { } shown ? _pickerKeys.IndexOf(shown) : -1;
        _picker.SelectId(index);
    }

    private void BuildArchivePicker()
    {
        var selected = _archivePicker.SelectedId;
        _archivePicker.Clear();
        _archivePicker.AddItem(Loc.GetString(_files.ArchiveRounds.Count == 0 ? "wg-case-archive-none" : "wg-case-archive-pick"), 0);
        foreach (var round in _files.ArchiveRounds)
        {
            _archivePicker.AddItem(Loc.GetString("wg-case-archive-round", ("round", round)), round);
        }

        _archivePicker.SelectId(_files.ArchiveRounds.Contains(selected) ? selected : 0);
    }

    private Control EntryControl(WGCaseFile file, WGCaseEntry entry, bool live)
    {
        var head = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 4 };
        if (_ticketMode)
        {
            var pick = new CheckBox { Pressed = _picked.Contains(entry.Id), ToolTip = Loc.GetString("wg-case-entry-pick") };
            pick.OnToggled += args =>
            {
                if (args.Pressed)
                    _picked.Add(entry.Id);
                else
                    _picked.Remove(entry.Id);
                UpdatePaste();
            };
            head.AddChild(pick);
        }

        var kind = Loc.GetString($"wg-case-kind-{entry.Kind}");
        var by = Loc.GetString("wg-case-entry-by", ("author", entry.Author), ("time", entry.Added.ToLocalTime().ToString("HH:mm")));
        head.AddChild(new Label
        {
            Text = entry.Title.Length > 0 ? $"{kind} · {entry.Title}" : kind,
            ClipText = true,
            HorizontalExpand = true,
            FontColorOverride = Color.FromHex("#9ec5ff"),
            ToolTip = by,
            MouseFilter = MouseFilterMode.Stop,
        });
        head.AddChild(new Label { Text = by, StyleClasses = { "LabelSubText" } });

        if (live)
        {
            var remove = new Button { Text = "×", ToolTip = Loc.GetString("wg-case-entry-remove"), StyleClasses = { "OpenBoth" } };
            remove.OnPressed += _ =>
            {
                if (AdminUIHelpers.TryConfirm(remove, _confirmations))
                    _files.RemoveEntry(file.Id, entry.Id);
            };
            head.AddChild(remove);
        }

        var text = new RichTextLabel { HorizontalExpand = true };
        text.SetMessage(FormattedMessage.FromUnformatted(entry.Text));

        return new PanelContainer
        {
            HorizontalExpand = true,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = entry.Kind == WGCaseEntryKind.Note ? NoteColor : EntryColor,
                ContentMarginLeftOverride = 6,
                ContentMarginRightOverride = 6,
                ContentMarginTopOverride = 3,
                ContentMarginBottomOverride = 3,
            },
            Children =
            {
                new BoxContainer { Orientation = LayoutOrientation.Vertical, Children = { head, text } },
            },
        };
    }
}
