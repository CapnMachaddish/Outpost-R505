using System.Linq;
using System.Text;
using Content.Client._WG.CaseFiles;
using Content.Shared._WG.CaseFiles;
using Content.Shared._WG.LogInvestigator;

namespace Content.Client._WG.LogInvestigator;

// The case file column: the picked log and the shown report go into the open case file.
public sealed partial class LogInvestigatorWindow
{
    [Dependency] private IEntityManager _entities = default!;

    private WGCaseFileClientSystem? _files;
    private WGCaseFilePanel? _casePanel;
    private LogReport? _report;

    private void InitializeCaseFiles()
    {
        var files = _entities.System<WGCaseFileClientSystem>();
        _files = files;
        AddLogButton.OnPressed += _ => AddSelectedLog();
        AddReportButton.OnPressed += _ => AddReport();
        CaseToggle.OnToggled += args => ShowCaseFiles(args.Pressed);
        files.Changed += UpdateCaseButtons;
        OnClose += () => files.Changed -= UpdateCaseButtons;
        UpdateCaseButtons();
    }

    private void ShowCaseFiles(bool show)
    {
        CaseColumn.Visible = show;
        if (show && _casePanel == null)
        {
            _casePanel = new WGCaseFilePanel(ticketMode: false) { VerticalExpand = true };
            CaseColumn.AddChild(_casePanel);
        }
    }

    /// <summary>The add buttons work only with a file of this round open; until then they say so.</summary>
    private void UpdateCaseButtons()
    {
        if (_files == null)
            return;

        var open = _files.ActiveLive != null;
        var tip = open ? null : Loc.GetString("wg-log-investigator-add-no-case");
        AddLogButton.Disabled = !open || _selected == null;
        AddLogButton.ToolTip = tip ?? Loc.GetString("wg-log-investigator-add-log-tooltip");
        AddReportButton.Visible = _report != null;
        AddReportButton.Disabled = !open;
        AddReportButton.ToolTip = tip ?? Loc.GetString("wg-log-investigator-add-report-tooltip");
    }

    private WGCaseEntry LogEntry(LogRow row)
    {
        return new WGCaseEntry
        {
            Kind = WGCaseEntryKind.Log,
            Title = $"{Time(row.Date)} [{row.Type}]",
            Text = row.Message,
            LogId = row.Id,
            LogRound = row.RoundId > 0 ? row.RoundId : _state?.RoundId,
        };
    }

    private void AddSelectedLog()
    {
        if (_selected is { } row)
            _files?.AddToActive(new List<WGCaseEntry> { LogEntry(row) });
    }

    /// <summary>Adds the shown report, a section to an entry, with the logs each section shows under its lines.</summary>
    private void AddReport()
    {
        if (_report is not { } report)
            return;

        var entries = new List<WGCaseEntry>();
        foreach (var section in report.Sections)
        {
            var text = new StringBuilder();
            foreach (var line in section.Lines)
            {
                text.AppendLine(line);
            }

            foreach (var row in section.Rows ?? Enumerable.Empty<LogRow>())
            {
                text.Append(Time(row.Date)).Append(" [").Append(row.Type).Append("] ").AppendLine(row.Message);
            }

            if (text.Length == 0)
                continue;

            entries.Add(new WGCaseEntry
            {
                Kind = WGCaseEntryKind.Report,
                Title = $"{report.Title} · {section.Title}",
                Text = text.ToString().TrimEnd(),
                LogRound = _state?.RoundId,
            });
        }

        _files?.AddToActive(entries);
    }
}
