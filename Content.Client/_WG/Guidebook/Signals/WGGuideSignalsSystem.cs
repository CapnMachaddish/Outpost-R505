using Content.Shared._WG.Guidebook;
using Content.Shared._WG.Guidebook.Signals;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.Client._WG.Guidebook.Signals;

/// <summary>
/// Carries the guidebook's reading signals: queues finished views and missed searches and sends them in batches, and
/// keeps the player's votes on the pages they have opened this connection. Works in the lobby; a server that never
/// answers only leaves the vote buttons unlit.
/// </summary>
public sealed partial class WGGuideSignalsSystem : EntitySystem
{
    /// <summary>The most views kept waiting; older ones are dropped first.</summary>
    public const int MaxQueuedViews = 120;

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IClientNetManager _net = default!;

    private readonly List<WGGuideView> _views = new();
    private readonly List<string> _misses = new();
    private readonly Dictionary<string, WGGuideVoteStateEvent> _votes = new();
    private readonly HashSet<string> _asked = new();

    /// <summary>Raised with a page whose stored vote arrived or changed.</summary>
    public event Action<string>? VoteChanged;

    /// <summary>Raised with a page and the Fluent id of why the server refused a vote on it.</summary>
    public event Action<string, string>? VoteRefused;

    /// <summary>Whether the server wants reading signals at all.</summary>
    public bool Enabled => _cfg.GetCVar(WGGuidebookServerCVars.Signals);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGGuideVoteStateEvent>(OnVoteState);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _views.Clear();
        _misses.Clear();
        _votes.Clear();
        _asked.Clear();
    }

    /// <summary>Queues a finished view for the next batch.</summary>
    public void QueueView(WGGuideView view)
    {
        if (!Enabled)
            return;

        if (_views.Count >= MaxQueuedViews)
            _views.RemoveAt(0);

        _views.Add(view);
    }

    /// <summary>Queues a search that found nothing for the next batch.</summary>
    public void QueueMiss(string query)
    {
        if (!Enabled || WGGuideSignalRules.NormalizeTerm(query) is not { } term || _misses.Contains(term))
            return;

        if (_misses.Count >= WGGuideSignalRules.MaxTermsPerBatch)
            _misses.RemoveAt(0);

        _misses.Add(term);
    }

    /// <summary>Sends everything queued, <see cref="WGGuideSignalRules.MaxViewsPerBatch"/> views a message.</summary>
    public void Send()
    {
        if (_views.Count == 0 && _misses.Count == 0 || !_net.IsConnected)
            return;

        var first = true;
        var index = 0;
        while (first || index < _views.Count)
        {
            var count = Math.Min(WGGuideSignalRules.MaxViewsPerBatch, _views.Count - index);
            var batch = new WGGuideSignalsBatchEvent
            {
                Views = _views.GetRange(index, count),
                Misses = first ? new List<string>(_misses) : new List<string>(),
            };
            RaiseNetworkEvent(batch);
            index += count;
            first = false;
        }

        _views.Clear();
        _misses.Clear();
    }

    /// <summary>Asks the server for the player's vote on a page, once a connection.</summary>
    public void RequestVote(string page)
    {
        if (!Enabled || !_net.IsConnected || !_asked.Add(page))
            return;

        RaiseNetworkEvent(new WGGuideVoteRequestEvent { Page = page });
    }

    /// <summary>
    /// The player's vote on the page as it reads now: true or false, with the reason for false. Null when they have none,
    /// or their vote was on an older text of the page.
    /// </summary>
    public (bool Helpful, string? Reason)? VoteFor(string page, string hash)
    {
        if (!_votes.TryGetValue(page, out var vote) || vote.Hash != hash)
            return null;

        return (vote.Helpful, vote.Reason);
    }

    /// <summary>Votes on a page. Shown as cast at once; the server's answer replaces it.</summary>
    public void Vote(string page, string hash, bool helpful, string? reason)
    {
        if (!Enabled || !_net.IsConnected || !WGGuideSignalRules.ValidHash(hash) || !WGGuideSignalRules.ValidVote(helpful, reason))
            return;

        _asked.Add(page);
        _votes[page] = new WGGuideVoteStateEvent { Page = page, Hash = hash, Helpful = helpful, Reason = reason };
        VoteChanged?.Invoke(page);
        RaiseNetworkEvent(new WGGuideVoteSubmitEvent { Page = page, Hash = hash, Helpful = helpful, Reason = reason });
    }

    private void OnVoteState(WGGuideVoteStateEvent ev)
    {
        if (ev.Error != null)
        {
            // The vote shown at once was not stored: ask again for the one that was.
            _votes.Remove(ev.Page);
            _asked.Remove(ev.Page);
            VoteChanged?.Invoke(ev.Page);
            VoteRefused?.Invoke(ev.Page, ev.Error);
            return;
        }

        _votes[ev.Page] = ev;
        VoteChanged?.Invoke(ev.Page);
    }
}
