using System.Globalization;
using System.Linq;
using Content.Shared._WG.PlayerPanel;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.PlayerPanel.Sections;

/// <summary>The Record tab: handover note, notes, bans, the session, whitelists and playtime.</summary>
public sealed class WGRecordControl : WGPlayerPanelSectionControl
{
    private readonly LineEdit _handover = new() { HorizontalExpand = true, SetHeight = WGPlayerPanelSizes.Button };
    private readonly RichTextLabel _handoverNote = Small(string.Empty);
    private readonly WGPanelLines _notes = Entries();
    private readonly WGPanelLines _bans = Entries();
    private readonly WGPanelLines _roleBans = Entries();
    private readonly BoxContainer _whitelists = WGPlayerPanelParts.Stack(0);
    private readonly WGPanelGrid _playtime = new(36, 2);
    private readonly Label _allRoles = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Text);
    private readonly Label _singleRoles = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Text);
    private readonly RichTextLabel _whitelistsHidden = Note(Loc.GetString("wg-player-panel-hidden"));

    private WGPanelBlock? _notesBlock;
    private WGPanelBlock? _bansBlock;
    private WGPanelBlock? _roleBansBlock;
    private Button? _kick;
    private Button? _addWhitelist;
    private Button? _removeWhitelist;

    /// <summary>What the lists show, so they stay as they are while it is the same.</summary>
    private readonly Dictionary<WGPanelLines, (List<WGPlayerPanelRecordEntry>? Entries, int Total)> _shown = new();
    private List<WGPlayerPanelPlaytime> _times = new();
    private bool? _whitelisted;

    /// <summary>The note the server last sent. The field only follows it while nothing else was typed.</summary>
    private string _savedHandover = string.Empty;

    /// <summary>What the viewer saved and the server hasn't sent back yet, as it was typed.</summary>
    private string? _submittedHandover;

    public override string Id => WGPlayerPanelIds.Record;

    private static WGPanelLines Entries()
    {
        return new WGPanelLines(2, WGPlayerPanelSizes.Date);
    }

    protected override void Build()
    {
        _handover.PlaceHolder = Loc.GetString("wg-player-panel-handover-placeholder");
        _handover.OnTextEntered += _ => SaveHandover();
        var handover = Block(Loc.GetString("wg-player-panel-heading-handover"));
        var field = WGPlayerPanelParts.Side(4, _handover, ActionButton("SetHandover", args: SubmitHandover));
        field.HorizontalExpand = true;
        handover.AddChild(field);
        handover.AddChild(_handoverNote);
        AddChild(handover);

        _notesBlock = Block(Loc.GetString("wg-player-panel-heading-notes"), ActionButton("OpenNotes"));
        _notesBlock.AddChild(_notes);
        AddChild(_notesBlock);

        _bansBlock = Block(Loc.GetString("wg-player-panel-heading-bans"), ActionButton("OpenBans"), ActionButton("Ban"));
        _bansBlock.AddChild(_bans);
        AddChild(_bansBlock);

        _roleBansBlock = Block(Loc.GetString("wg-player-panel-heading-role-bans"));
        _roleBansBlock.AddChild(_roleBans);
        AddChild(_roleBansBlock);

        _kick = ActionButton("Kick", "arrow-right-from-bracket");
        _kick.MinWidth = WGPlayerPanelSizes.KickButton;
        var consequence = Note(Loc.GetString("wg-player-panel-kick-line"));
        consequence.VerticalAlignment = VAlignment.Center;
        var kick = new WGPanelTextRow(12, consequence, _kick, consequence);
        var session = Block(Loc.GetString("wg-player-panel-heading-session"));
        session.AddChild(kick);
        AddChild(session);

        _addWhitelist = ActionButton("AddWhitelist");
        _removeWhitelist = ActionButton("RemoveWhitelist");
        var whitelists = Block(Loc.GetString("wg-player-panel-heading-whitelists"), ActionButton("OpenWhitelists"));
        var allRoles = new WGPanelLine(WGPlayerPanelParts.Label(Loc.GetString("wg-player-panel-line-whitelist"), WGPanelStyle.Muted), 12, _allRoles, _addWhitelist, _removeWhitelist);
        // As high as its button, so its texts stand in the middle of it.
        allRoles.Key.MinHeight = WGPlayerPanelSizes.Button;
        _whitelists.AddChild(Lines(
            allRoles,
            new WGPanelLine(WGPlayerPanelParts.Label(Loc.GetString("wg-player-panel-line-role-whitelists"), WGPanelStyle.Muted), 12, _singleRoles)));
        whitelists.AddChild(_whitelists);
        whitelists.AddChild(_whitelistsHidden);
        AddChild(whitelists);

        var playtime = Block(Loc.GetString("wg-player-panel-heading-playtime"));
        playtime.AddChild(_playtime);
        AddChild(playtime);
    }

    protected override void SubjectChanged()
    {
        _handover.Text = string.Empty;
        _savedHandover = string.Empty;
        _submittedHandover = null;
    }

    protected override void ViewChanged()
    {
        if (_kick != null && !View.Connected && Allowed("Kick"))
        {
            WGPlayerPanelParts.SetOff(_kick, true);
            _kick.ToolTip = Loc.GetString("wg-player-panel-kick-offline");
        }

        ShowWhitelistButton();
    }

    protected override void WidthChanged()
    {
        ShowPlaytime();
    }

    protected override void Show(WGPlayerPanelData data)
    {
        if (data is not WGPlayerPanelRecordData record)
            return;

        // The viewer's own note comes back trimmed. The field takes that over too, unless they typed on after saving.
        var saved = _submittedHandover != null && WGPlayerPanelIds.TrimHandover(_submittedHandover) == record.Handover;
        if (_handover.Text == _savedHandover || saved && _handover.Text == _submittedHandover)
            _handover.Text = record.Handover;

        if (saved)
            _submittedHandover = null;

        _savedHandover = record.Handover;
        var explanation = Loc.GetString("wg-player-panel-handover-note");
        WGPlayerPanelParts.SetRich(_handoverNote, record.Handover.Length > 0
            ? string.Concat(Loc.GetString("wg-player-panel-handover-by", ("by", record.HandoverBy)), " ", explanation)
            : explanation);

        Fill(_notesBlock, _notes, record.Notes, record.NotesTotal);
        Fill(_bansBlock, _bans, record.Bans, record.BansTotal);
        Fill(_roleBansBlock, _roleBans, record.RoleBans, record.RoleBansTotal);

        _whitelisted = record.Whitelisted;
        _whitelists.Visible = _whitelisted != null;
        _whitelistsHidden.Visible = _whitelisted == null;
        _allRoles.Text = Loc.GetString(_whitelisted == true ? "wg-player-panel-yes" : "wg-player-panel-no");
        _singleRoles.Text = record.JobWhitelists?.ToString() ?? Loc.GetString("wg-player-panel-hidden");
        ShowWhitelistButton();

        if (_times.SequenceEqual(record.Playtime) && _playtime.ChildCount > 0)
            return;

        _times = record.Playtime;
        ShowPlaytime();
    }

    /// <summary>Only the one of the two that would change something.</summary>
    private void ShowWhitelistButton()
    {
        if (_addWhitelist != null)
            _addWhitelist.Visible = _whitelisted != true && Listed("AddWhitelist");

        if (_removeWhitelist != null)
            _removeWhitelist.Visible = _whitelisted == true && Listed("RemoveWhitelist");
    }

    /// <summary>Name and hours, twice in a row where there is room.</summary>
    private void ShowPlaytime()
    {
        _playtime.RemoveAllChildren();
        _playtime.Columns = _times.Count > 0 && Wide ? 2 : 1;
        if (_times.Count == 0)
        {
            _playtime.AddChild(Note(Loc.GetString("wg-player-panel-none")));
            return;
        }

        for (var i = 0; i < _times.Count; i++)
        {
            var name = WGPlayerPanelParts.Label(_times[i].Name, WGPanelStyle.Muted);
            name.ClipText = true;
            name.HorizontalExpand = true;
            name.ToolTip = _times[i].Name;
            name.MouseFilter = MouseFilterMode.Pass;
            var hours = WGPlayerPanelParts.Label(Loc.GetString("wg-player-panel-hours", ("hours", (int) _times[i].Time.TotalHours)), WGPanelStyle.Text);
            _playtime.AddChild(WGPlayerPanelParts.Side(12, name, hours));
        }
    }

    private void SaveHandover()
    {
        if (Allowed("SetHandover"))
            Run("SetHandover", SubmitHandover());
    }

    private WGPlayerPanelArgs SubmitHandover()
    {
        _submittedHandover = _handover.Text;
        return new WGPlayerPanelTextArgs(_handover.Text);
    }

    /// <summary>Entries with their date and author; what the viewer may not see says so.</summary>
    private void Fill(WGPanelBlock? block, WGPanelLines box, List<WGPlayerPanelRecordEntry>? entries, int total)
    {
        if (_shown.TryGetValue(box, out var shown) && shown.Total == total
            && (entries == null ? shown.Entries == null : shown.Entries != null && shown.Entries.SequenceEqual(entries)))
            return;

        _shown[box] = (entries, total);
        if (block != null)
            block.Count = entries == null ? null : total.ToString();

        box.RemoveAllChildren();
        if (entries == null)
        {
            box.AddChild(Note(Loc.GetString("wg-player-panel-hidden")));
            return;
        }

        foreach (var entry in entries)
        {
            var text = entry.By.Length > 0
                ? Loc.GetString("wg-player-panel-entry-by", ("text", entry.Text), ("by", entry.By))
                : entry.Text;
            if (!entry.Running)
                text = Loc.GetString("wg-player-panel-entry-over", ("text", text));

            box.AddChild(WGPlayerPanelParts.TimeLine(entry.When.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), text,
                color: entry.Running ? WGPanelStyle.Text : WGPanelStyle.Muted));
        }

        if (entries.Count == 0)
            box.AddChild(Note(Loc.GetString("wg-player-panel-none")));
        else if (total > entries.Count)
            box.AddChild(Note(Loc.GetString("wg-player-panel-more", ("count", total - entries.Count))));
    }
}
