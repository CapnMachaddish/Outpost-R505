using System.Linq;
using Content.Shared._WG.PlayerPanel;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.PlayerPanel.Sections;

/// <summary>The Overview tab: problems, the account, the character, notes and bans, and the two full heals.</summary>
public sealed class WGOverviewControl : WGPlayerPanelSectionControl
{
    private const string NotesLine = "wg-player-panel-line-notes";
    private const string BansLine = "wg-player-panel-line-bans";

    /// <summary>Lines that aren't repeated in the lists: the header has the first three, On File the others.</summary>
    private static readonly string[] Elsewhere =
        { "wg-player-panel-line-name", "wg-player-panel-line-username", "wg-player-panel-line-connection", NotesLine, BansLine };

    private readonly BoxContainer _problems = WGPlayerPanelParts.Stack(4);
    private readonly WGPanelGrid _columns = new(24, WGPlayerPanelSizes.BlockGap);
    private readonly WGPanelBlock _account = Block(Loc.GetString("wg-player-panel-heading-account"));
    private readonly WGPanelBlock _character = Block(Loc.GetString("wg-player-panel-heading-character"));
    private readonly WGPanelLines _accountLines = Lines();
    private readonly WGPanelLines _characterLines = Lines();
    private readonly WGPanelBlock _file = Block(Loc.GetString("wg-player-panel-heading-on-file"));
    private readonly Label _notes = Counter();
    private readonly Label _bans = Counter();

    private List<WGPlayerPanelProblem>? _shownProblems;
    private List<WGPlayerPanelLine>? _shownAccount;
    private List<WGPlayerPanelLine>? _shownCharacter;

    public override string Id => WGPlayerPanelIds.Overview;

    /// <summary>The two lists, for tests.</summary>
    public Control Account => _account;
    public Control Character => _character;

    private static Label Counter()
    {
        var label = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Text);
        label.MouseFilter = MouseFilterMode.Pass;
        return label;
    }

    protected override void Build()
    {
        AddChild(_problems);

        _account.AddChild(_accountLines);
        _account.VerticalAlignment = VAlignment.Top;
        _character.AddChild(_characterLines);
        _character.VerticalAlignment = VAlignment.Top;
        _columns.AddChild(_account);
        _columns.AddChild(_character);
        AddChild(_columns);

        // The Record section's actions, which stand here beside their counts as well.
        var file = new WrapContainer { SeparationOverride = 24, CrossSeparationOverride = 4, HorizontalExpand = true };
        file.AddChild(WGPlayerPanelParts.Side(6,
            WGPlayerPanelParts.Label(Loc.GetString(NotesLine), WGPanelStyle.Muted),
            _notes,
            ActionButton("OpenNotes", section: WGPlayerPanelIds.Record)));
        file.AddChild(WGPlayerPanelParts.Side(6,
            WGPlayerPanelParts.Label(Loc.GetString(BansLine), WGPanelStyle.Muted),
            _bans,
            ActionButton("OpenBans", section: WGPlayerPanelIds.Record),
            ActionButton("Ban", section: WGPlayerPanelIds.Record)));
        _file.AddChild(file);
        AddChild(_file);

        var heals = Block(Loc.GetString("wg-player-panel-heading-heals"));
        heals.AddChild(Heal(ActionButton("SecondChance", "heart-pulse", section: WGPlayerPanelIds.Header), "wg-player-panel-second-chance-line"));
        heals.AddChild(Heal(ActionButton("Rejuvenate", "heart-circle-bolt"), "wg-player-panel-rejuvenate-line"));
        heals.AddChild(Small(Loc.GetString("wg-player-panel-heals-both")));
        AddChild(heals);
    }

    private static Control Heal(Button button, string line)
    {
        button.MinWidth = WGPlayerPanelSizes.HealButton;
        var text = Note(Loc.GetString(line));
        text.VerticalAlignment = VAlignment.Center;
        return new WGPanelTextRow(12, text, button, text);
    }

    protected override void WidthChanged()
    {
        _columns.Columns = Wide ? 2 : 1;
    }

    protected override void ViewChanged()
    {
        _file.Visible = HasTab(WGPlayerPanelIds.Record);
        // A problem's button leads to a tab the viewer may have got or lost.
        _shownProblems = null;
    }

    protected override void Show(WGPlayerPanelData data)
    {
        if (data is not WGPlayerPanelOverviewData overview)
            return;

        if (_shownProblems == null || !_shownProblems.SequenceEqual(overview.Problems))
        {
            _shownProblems = overview.Problems;
            _problems.RemoveAllChildren();
            foreach (var problem in overview.Problems)
            {
                _problems.AddChild(Problem(problem));
            }

            if (overview.Problems.Count == 0)
            {
                _problems.AddChild(WGPlayerPanelParts.Side(8,
                    new WGPanelIcon("circle-check", WGPanelStyle.Good, size: WGPlayerPanelSizes.NoticeIcon),
                    WGPlayerPanelParts.Label(Loc.GetString("wg-player-panel-no-problems"), WGPanelStyle.Muted)));
            }
        }

        Count(_notes, overview.Account, NotesLine);
        Count(_bans, overview.Account, BansLine);
        Fill(_accountLines, overview.Account, ref _shownAccount);
        Fill(_characterLines, overview.Character, ref _shownCharacter);
        _account.Visible = _accountLines.ChildCount > 0;
        _character.Visible = _characterLines.ChildCount > 0;
        _columns.Visible = _account.Visible || _character.Visible;
    }

    private Control Problem(WGPlayerPanelProblem problem)
    {
        var text = Text(problem.Text);
        text.VerticalAlignment = VAlignment.Center;
        var row = new WGPanelTextRow(8, text, new WGPanelIcon(problem.Icon, WGPanelStyle.Caution, size: WGPlayerPanelSizes.NoticeIcon), text);
        if (problem.Ticket)
            row.AddChild(ActionButton("AHelp", section: WGPlayerPanelIds.Header, text: Loc.GetString("wg-player-panel-open-ticket")));
        else if (problem.Tab is { } tab && HasTab(tab))
            row.AddChild(MakeButton(Loc.GetString("wg-player-panel-open-tab"), null, _ => OpenTab(tab)));

        var panel = new PanelContainer { StyleClasses = { WGPanelStyle.Notice }, HorizontalExpand = true };
        panel.AddChild(row);
        return panel;
    }

    /// <summary>A count, or a question mark when the viewer wasn't sent it.</summary>
    private static void Count(Label label, List<WGPlayerPanelLine> lines, string name)
    {
        var count = lines.FirstOrDefault(line => line.Name.Id == name)?.Value;
        label.Text = count ?? "?";
        label.ToolTip = count == null ? Loc.GetString("wg-player-panel-hidden") : null;
    }

    private static void Fill(WGPanelLines box, List<WGPlayerPanelLine> lines, ref List<WGPlayerPanelLine>? shown)
    {
        if (shown != null && shown.SequenceEqual(lines))
            return;

        shown = lines;
        box.RemoveAllChildren();
        foreach (var line in lines)
        {
            if (Array.IndexOf(Elsewhere, line.Name.Id) >= 0)
                continue;

            var color = line.Name.Id == "wg-player-panel-line-state" ? ColorOf(line.Value) : WGPanelStyle.Text;
            box.AddChild(WGPlayerPanelParts.Line(Loc.GetString(line.Name), line.Value, color));
        }
    }

    /// <summary>The color of a state that was sent as a word, with more in brackets or without.</summary>
    private static string ColorOf(string word)
    {
        foreach (var state in new[] { WGPlayerPanelState.Alive, WGPlayerPanelState.Hurt, WGPlayerPanelState.Critical, WGPlayerPanelState.Dead })
        {
            if (Loc.GetString($"wg-player-panel-state-{state.ToString().ToLowerInvariant()}") is var name && (word == name || word.StartsWith(string.Concat(name, " ("), StringComparison.Ordinal)))
                return WGPanelStyle.ColorOf(state);
        }

        return WGPanelStyle.Text;
    }
}
