using Content.Shared._WG.Mentors;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Mentors;

/// <summary>
/// The leaderboard for a period, as a table with the asker's own row picked out: in the mentor window for mentors,
/// and in the staff Mentors tab, where the server adds escalations and fallbacks.
/// </summary>
public sealed partial class MentorBoardControl : BoxContainer
{
    [Dependency] private IEntitySystemManager _systems = default!;

    private readonly ButtonGroup _periods = new();
    private readonly Label _mine = new() { ClipText = true, HorizontalExpand = true, Align = Label.AlignMode.Right };
    private readonly Label _fallbacks = new() { StyleClasses = { "LabelSubText" } };
    private readonly Label _empty;
    private readonly GridContainer _grid = new() { HorizontalExpand = true, HSeparationOverride = 12, VSeparationOverride = 4 };
    private MentorBoardPeriod _period = MentorBoardPeriod.Week;
    private WGClientMentorPageSystem? _system;

    public MentorBoardControl()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        SeparationOverride = 4;

        var row = MentorUi.Row();
        AddPeriod(row, MentorBoardPeriod.Week, "wg-mentor-board-week", "OpenRight");
        AddPeriod(row, MentorBoardPeriod.Month, "wg-mentor-board-month", "OpenBoth");
        AddPeriod(row, MentorBoardPeriod.All, "wg-mentor-board-all", "OpenLeft");
        _mine.Margin = new Thickness(8, 0, 0, 0);
        row.AddChild(_mine);
        AddChild(row);

        _empty = MentorUi.Note(Loc.GetString("wg-mentor-board-empty"));
        var table = MentorUi.Column(4);
        table.Margin = new Thickness(8, 6);
        table.AddChild(_grid);
        table.AddChild(_empty);
        AddChild(MentorUi.Dark(MentorUi.Scroll(table)));
        AddChild(_fallbacks);
    }

    private void AddPeriod(BoxContainer row, MentorBoardPeriod period, string text, string style)
    {
        var button = MentorUi.Toggle(Loc.GetString(text), style, period == _period);
        button.Group = _periods;
        button.OnPressed += _ =>
        {
            _period = period;
            Request();
        };
        row.AddChild(button);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        if (_systems.TryGetEntitySystem(out _system))
            _system.BoardReceived += OnBoard;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_system != null)
            _system.BoardReceived -= OnBoard;
        _system = null;
    }

    /// <summary>Asks the server for the selected period.</summary>
    public void Request()
    {
        _system?.RequestBoard(_period);
    }

    private void OnBoard(WGMentorBoardEvent ev)
    {
        if (ev.Period != _period)
            return;

        // My stats: the viewer's place and own numbers, which their row in the table repeats in colour.
        MentorUi.SetLine(_mine, ev.Mine is { } own
            ? Loc.GetString("wg-mentor-board-mine", ("rank", ev.MyRank), ("total", ev.Rows.Count),
                ("resolved", own.Resolved), ("assists", own.Assists),
                ("percent", own.Rated >= MentorBoardRules.MinRatingsShown ? (object) (100 * own.Helpful / own.Rated) : "none"))
            : "");

        _fallbacks.Visible = ev.Staff;
        _fallbacks.Text = Loc.GetString("wg-mentor-board-fallbacks", ("count", ev.Fallbacks));

        _grid.RemoveAllChildren();
        _grid.Visible = ev.Rows.Count > 0;
        _empty.Visible = ev.Rows.Count == 0;
        if (ev.Rows.Count == 0)
            return;

        // The helpful count is the board's first sort key; staff see it beside the share, mentors see the share.
        _grid.Columns = ev.Staff ? 10 : 8;
        Header("wg-mentor-board-col-rank", false);
        Header("wg-mentor-board-col-mentor", true);
        Header("wg-mentor-board-col-resolved", false);
        if (ev.Staff)
            Header("wg-mentor-board-col-helpful", false);
        Header("wg-mentor-board-col-rating", false);
        Header("wg-mentor-board-col-first-answer", false);
        Header("wg-mentor-board-col-assists", false);
        Header("wg-mentor-board-col-watches", false);
        Header("wg-mentor-board-col-critters", false);
        if (ev.Staff)
            Header("wg-mentor-board-col-escalations", false);

        for (var i = 0; i < ev.Rows.Count; i++)
        {
            var row = ev.Rows[i];
            Color? color = ev.Mine != null && i + 1 == ev.MyRank ? MentorUi.Own : null;
            Cell((i + 1).ToString(), color);
            Cell(row.Name, color, name: true);
            Cell(row.Resolved.ToString(), color);
            if (ev.Staff)
                Cell(row.Helpful.ToString(), color);
            Cell(Share(row), row.Rated >= MentorBoardRules.MinRatingsShown ? color : Color.Gray);
            Cell(row.MedianFirstAnswer is { } seconds ? Duration(seconds) : "-", color);
            Cell(row.Assists.ToString(), color);
            Cell(row.Watches.ToString(), color);
            Cell(row.CritterVisits.ToString(), color);
            if (ev.Staff)
                Cell(row.Escalations.ToString(), color);
        }
    }

    /// <summary>The share of rated tickets found helpful, or a note when there are too few ratings to show one.</summary>
    private static string Share(MentorBoardRow row)
    {
        return row.Rated >= MentorBoardRules.MinRatingsShown
            ? Loc.GetString("wg-mentor-board-share", ("percent", 100 * row.Helpful / row.Rated))
            : Loc.GetString("wg-mentor-board-few-ratings");
    }

    private static string Duration(float seconds)
    {
        var span = TimeSpan.FromSeconds(seconds);
        return span.TotalHours >= 1 ? span.ToString(@"h\:mm\:ss") : span.ToString(@"m\:ss");
    }

    private void Header(string text, bool name)
    {
        _grid.AddChild(new Label
        {
            Text = Loc.GetString(text),
            StyleClasses = { "LabelSubText" },
            HorizontalExpand = name,
            Align = name ? Label.AlignMode.Left : Label.AlignMode.Right,
        });
    }

    /// <summary>A table cell: the name column takes the spare width and clips, the numbers sit right.</summary>
    private void Cell(string text, Color? color, bool name = false)
    {
        _grid.AddChild(new Label
        {
            Text = text,
            FontColorOverride = color,
            HorizontalExpand = name,
            ClipText = name,
            ToolTip = name ? text : null,
            MouseFilter = name ? MouseFilterMode.Stop : MouseFilterMode.Ignore,
            Align = name ? Label.AlignMode.Left : Label.AlignMode.Right,
        });
    }
}
