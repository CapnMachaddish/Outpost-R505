using Content.Client._WG.Guidebook.Signals;
using Content.Shared._WG.Guidebook;
using Content.Shared._WG.Guidebook.Signals;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._WG.Guidebook.UI;

public sealed partial class WGGuidebookWindow
{
    /// <summary>How often queued views and missed searches are sent while the window is open.</summary>
    public static readonly TimeSpan SignalsSendInterval = TimeSpan.FromMinutes(1);

    [Dependency] private IGameTiming _signalsTiming = default!;
    private IConfigurationManager _signalsCfg => _cfg;
    [Dependency] private IClipboardManager _signalsClipboard = default!;

    private readonly WGGuideDwellClock _dwell = new();
    private WGGuideSignalsSystem _signals = default!;
    private WGGuideSignalsFooter _signalsFooter = default!;
    private WGGuideSignalsTicker _signalsTicker = default!;
    private TimeSpan _signalsNextSend;
    private string? _signalsVoted;
    private string _signalsWebUrl = string.Empty;

    /// <summary>The page currently being timed for reading totals, or null.</summary>
    public string? TimedPage => _dwell.Page;

    partial void InitSignals()
    {
        _signals = _entMan.System<WGGuideSignalsSystem>();

        _signalsFooter = new WGGuideSignalsFooter();
        FooterSignals.AddChild(_signalsFooter);
        _signalsFooter.Voted += OnSignalsVoted;
        _signalsFooter.ReportPressed += OnSignalsReport;
        _signalsFooter.CopyPressed += OnSignalsCopy;

        _signalsTicker = new WGGuideSignalsTicker();
        Toolbar.AddChild(_signalsTicker);
        _signalsTicker.Ticked += OnSignalsTick;

        PageShown += OnSignalsPageShown;
        HomeShown += OnSignalsHomeShown;
        WindowOpened += OnSignalsWindowOpened;
        WindowClosed += OnSignalsWindowClosed;
        WindowDisposed += OnSignalsDisposed;
        SearchMissed += OnSignalsSearchMissed;
        _signals.VoteChanged += OnSignalsVoteChanged;
        _signals.VoteRefused += OnSignalsVoteRefused;
        _signalsCfg.OnValueChanged(WGGuidebookServerCVars.WebUrl, OnSignalsWebUrlChanged, true);
        InitReports();
    }

    /// <summary>
    /// The web guidebook link for the open page and section, or null when no web address is set or no page is open.
    /// </summary>
    public string? PageWebLink()
    {
        if (_signalsWebUrl.Length == 0 || CurrentEntry is not { } entry)
            return null;

        return WebLink(_signalsWebUrl, entry.Id, SignalsSection());
    }

    /// <summary>The link for a page on the web guidebook at <paramref name="url"/>, with its section as the fragment.</summary>
    public static string WebLink(string url, string page, string? section)
    {
        var separator = url.Contains('?') ? "&" : "?";
        var link = $"{url}{separator}page={page}";
        return section == null ? link : $"{link}#{section}";
    }

    /// <summary>The section in view: the anchor the page was opened at, else the heading the outline marks as current.</summary>
    private string? SignalsSection()
    {
        if (CurrentAnchor is { Length: > 0 } anchor)
            return anchor;

        if (CurrentPage is { } page && _outlineCurrent >= 0 && _outlineCurrent < page.Headings.Count)
            return page.Headings[_outlineCurrent].Slug;

        return null;
    }

    private void OnSignalsPageShown(GuideEntry entry, WGGuidePage page, string? anchor)
    {
        QueueSignalsView(_dwell.Show(entry.Id, _signalsTiming.RealTime));

        _signalsVoted = null;
        _signalsFooter.SetCopied(false);
        _signalsFooter.SetCopyVisible(_signalsWebUrl.Length > 0);

        var ratable = _signals.Enabled && !entry.RuleEntry;
        _signalsFooter.SetRatable(ratable);
        if (!ratable)
            return;

        _signalsFooter.ShowVote(_signals.VoteFor(entry.Id, page.HashHex));
        _signals.RequestVote(entry.Id);
    }

    private void OnSignalsHomeShown()
    {
        QueueSignalsView(_dwell.Stop(_signalsTiming.RealTime));
    }

    private void OnSignalsWindowOpened()
    {
        // Reopened on the page it closed on: time it again, whether or not the page is drawn anew.
        if (CurrentEntry is { } entry)
            _dwell.Show(entry.Id, _signalsTiming.RealTime);

        _signalsNextSend = _signalsTiming.RealTime + SignalsSendInterval;
    }

    private void OnSignalsWindowClosed()
    {
        QueueSignalsView(_dwell.Stop(_signalsTiming.RealTime));
        _signals.Send();
    }

    private void OnSignalsTick()
    {
        var now = _signalsTiming.RealTime;
        if (now < _signalsNextSend)
            return;

        _signalsNextSend = now + SignalsSendInterval;
        _signals.Send();
    }

    private void OnSignalsSearchMissed(string query)
    {
        _signals.QueueMiss(query);
    }

    private void QueueSignalsView(WGGuideView? view)
    {
        if (view != null)
            _signals.QueueView(view);
    }

    private void OnSignalsVoted(bool helpful, string? reason)
    {
        if (CurrentEntry is not { } entry || CurrentPage is not { } page)
            return;

        _signalsVoted = entry.Id;
        _signals.Vote(entry.Id, page.HashHex, helpful, reason);
        if (!_signals.Enabled)
            _signalsFooter.ShowVote(null);
    }

    private void OnSignalsVoteChanged(string id)
    {
        if (CurrentEntry is not { } entry || entry.Id != id || CurrentPage is not { } page)
            return;

        _signalsFooter.ShowVote(_signals.VoteFor(id, page.HashHex), _signalsVoted == id);
    }

    private void OnSignalsVoteRefused(string id, string error)
    {
        if (CurrentEntry is not { } entry || entry.Id != id)
            return;

        _signalsVoted = null;
        _signalsFooter.ShowStatus(Loc.GetString(error));
    }

    private void OnSignalsReport()
    {
        OpenReport();
    }

    private void OnSignalsCopy()
    {
        if (PageWebLink() is not { } link)
            return;

        _signalsClipboard.SetText(link);
        _signalsFooter.SetCopied(true);
    }

    private void OnSignalsWebUrlChanged(string url)
    {
        _signalsWebUrl = url.Trim();
        _signalsFooter.SetCopyVisible(_signalsWebUrl.Length > 0 && CurrentEntry != null);
    }

    private void OnSignalsDisposed()
    {
        QueueSignalsView(_dwell.Stop(_signalsTiming.RealTime));
        _signals.Send();
        _signals.VoteChanged -= OnSignalsVoteChanged;
        _signals.VoteRefused -= OnSignalsVoteRefused;
        _signalsCfg.UnsubValueChanged(WGGuidebookServerCVars.WebUrl, OnSignalsWebUrlChanged);
    }
}
