using Content.Shared._WG.Guidebook.Signals;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Client._WG.Guidebook.Signals;

/// <summary>
/// Sends the player's page reports and carries the answers back, and asks for staff replies to their reports when the
/// guidebook opens. Replies the player dismisses are marked seen on the server.
/// </summary>
public sealed partial class WGGuideReportClientSystem : EntitySystem
{
    /// <summary>Replies are asked for at most this often, however often the guidebook opens.</summary>
    public static readonly TimeSpan RepliesInterval = TimeSpan.FromMinutes(5);

    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;

    private TimeSpan? _nextReplies;

    /// <summary>Raised with the server's answer to a report.</summary>
    public event Action<WGGuideReportResultEvent>? ResultReceived;

    /// <summary>Raised with staff replies the player has not dismissed.</summary>
    public event Action<List<WGGuideReportReply>>? RepliesReceived;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGGuideReportResultEvent>(ev => ResultReceived?.Invoke(ev));
        SubscribeNetworkEvent<WGGuideReportRepliesEvent>(ev => RepliesReceived?.Invoke(ev.Replies));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _nextReplies = null;
    }

    /// <summary>Sends a report. False when it fails the checks the server would make on its text, or there is no server.</summary>
    public bool Submit(string page, string hash, string? heading, string text)
    {
        if (!_net.IsConnected || WGGuideReportRules.CleanText(text) is not { } clean || !WGGuideSignalRules.ValidHash(hash))
            return false;

        RaiseNetworkEvent(new WGGuideReportSubmitEvent
        {
            Page = page,
            Hash = hash,
            Heading = WGGuideReportRules.ValidHeading(heading) ? heading : null,
            Text = clean,
        });
        return true;
    }

    /// <summary>Asks for replies, unless it was asked within <see cref="RepliesInterval"/>.</summary>
    public void RequestReplies()
    {
        var now = _timing.RealTime;
        if (!_net.IsConnected || _nextReplies is { } next && now < next)
            return;

        _nextReplies = now + RepliesInterval;
        RaiseNetworkEvent(new WGGuideReportRepliesRequestEvent());
    }

    /// <summary>Tells the server the player dismissed these replies.</summary>
    public void MarkSeen(List<int> ids)
    {
        if (!_net.IsConnected || ids.Count == 0)
            return;

        RaiseNetworkEvent(new WGGuideReportRepliesSeenEvent { Ids = new List<int>(ids) });
    }
}
