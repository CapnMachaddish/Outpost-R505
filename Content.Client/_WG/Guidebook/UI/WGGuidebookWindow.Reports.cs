using Content.Client._WG.Guidebook.Signals;
using Content.Shared._WG.Guidebook.Signals;
using Content.Shared.Guidebook;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.UI;

public sealed partial class WGGuidebookWindow
{
    private WGGuideReportClientSystem _reports = default!;
    private WGGuideReportReplyNotice _replyNotice = default!;
    private WGGuideReportWindow? _reportWindow;

    /// <summary>Called from <c>InitSignals</c>: the report form, and the strip that shows staff replies.</summary>
    private void InitReports()
    {
        _reports = _entMan.System<WGGuideReportClientSystem>();

        _replyNotice = new WGGuideReportReplyNotice();
        CentrePane.AddChild(_replyNotice);
        _replyNotice.SetPositionInParent(1);
        _replyNotice.Dismissed += OnReplyNoticeDismissed;

        _reports.ResultReceived += OnReportResult;
        _reports.RepliesReceived += OnReportReplies;
        WindowOpened += OnReportsWindowOpened;
        WindowDisposed += OnReportsDisposed;
    }

    /// <summary>Opens the report form for the page on show, or brings it forward if it is already open for that page.</summary>
    public void OpenReport()
    {
        if (CurrentEntry is not { } entry || CurrentPage is not { } page)
            return;

        if (_reportWindow is { } open)
        {
            if (open.Page == entry.Id)
            {
                open.MoveToFront();
                return;
            }

            open.Close();
        }

        var headings = new List<(string Text, string Slug)>();
        foreach (var heading in page.Headings)
        {
            headings.Add((heading.Text, heading.Slug));
        }

        var window = new WGGuideReportWindow(entry.Id, page.HashHex, Loc.GetString(entry.Name), headings, SignalsSection());
        window.Sent += (section, text) =>
        {
            if (!_reports.Submit(window.Page, window.Hash, section, text))
                window.ShowError(Loc.GetString("wg-guidebook-report-error-offline"));
        };
        window.OnClose += () =>
        {
            if (_reportWindow == window)
                _reportWindow = null;
        };

        _reportWindow = window;
        window.OpenCentered();
    }

    private void OnReportResult(WGGuideReportResultEvent ev)
    {
        if (_reportWindow is not { } window || window.Page != ev.Page)
            return;

        if (ev.Error != null)
            window.ShowError(Loc.GetString(ev.Error));
        else
            window.ShowSent(ev.Id);
    }

    private void OnReportReplies(List<WGGuideReportReply> replies)
    {
        _replyNotice.Show(replies, ReportPageName);
    }

    private string ReportPageName(string id)
    {
        return TryGetEntry(new ProtoId<GuideEntryPrototype>(id), out var entry) && entry != null
            ? Loc.GetString(entry.Name)
            : id;
    }

    private void OnReplyNoticeDismissed(List<int> ids)
    {
        _reports.MarkSeen(ids);
    }

    private void OnReportsWindowOpened()
    {
        _reports.RequestReplies();
    }

    private void OnReportsDisposed()
    {
        _reports.ResultReceived -= OnReportResult;
        _reports.RepliesReceived -= OnReportReplies;
        _reportWindow?.Close();
        _reportWindow = null;
    }
}
