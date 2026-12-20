using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared._WG.Guidebook;
using Content.Shared._WG.Guidebook.Signals;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Guidebook.Signals;

/// <summary>
/// The guidebook's own report queue: players report a problem with a page from its footer, staff handle the reports on
/// the panel, and a reply reaches the player the next time they open the guidebook. Kept apart from the Feedback
/// module's bug reports.
/// </summary>
public sealed partial class WGGuideReportSystem : EntitySystem
{
    /// <summary>Most reports a player may try to send in a minute, before the daily limit is looked up.</summary>
    public const int SubmitsPerMinute = 5;

    /// <summary>Most reply lookups or dismissals a player may make in a minute.</summary>
    public const int ReplyRequestsPerMinute = 10;

    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WGGuideSignalsSystem _signals = default!;

    private readonly WGGuideRateLimiter _submitLimit = new(SubmitsPerMinute, TimeSpan.FromMinutes(1));
    private readonly WGGuideRateLimiter _replyLimit = new(ReplyRequestsPerMinute, TimeSpan.FromMinutes(1));
    private TimeSpan _nextPrune;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGGuideReportSubmitEvent>(OnSubmit);
        SubscribeNetworkEvent<WGGuideReportRepliesRequestEvent>(OnRepliesRequest);
        SubscribeNetworkEvent<WGGuideReportRepliesSeenEvent>(OnRepliesSeen);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.RealTime;
        if (now < _nextPrune)
            return;

        _nextPrune = now + TimeSpan.FromMinutes(5);
        _submitLimit.Prune(now);
        _replyLimit.Prune(now);
    }

    /// <summary>
    /// Checks a report and stores it. Returns its number, or the Fluent id of why it was refused: a page that takes no
    /// reports, a bad hash, text too short or too long, or the player's daily limit reached. A section slug that isn't
    /// one is dropped.
    /// </summary>
    public async Task<(int Id, string? Error)> FileAsync(NetUserId user, string page, string hash, string? heading, string text)
    {
        var perDay = _cfg.GetCVar(WGGuidebookServerCVars.ReportsPerDay);
        if (perDay <= 0)
            return (0, "wg-guidebook-report-error-disabled");

        if (!_signals.Countable(page) || !WGGuideSignalRules.ValidHash(hash))
            return (0, "wg-guidebook-report-error-invalid");

        if (WGGuideReportRules.CleanText(text) is not { } clean)
            return (0, "wg-guidebook-report-error-length");

        var now = DateTime.UtcNow;
        if (await _db.CountGuidebookReportsSinceAsync(user.UserId, now.AddDays(-1)) >= perDay)
            return (0, "wg-guidebook-report-error-limit");

        var id = await _db.AddGuidebookReportAsync(new WolfgateGuidebookReport
        {
            PlayerUserId = user.UserId,
            Page = page,
            Heading = WGGuideReportRules.ValidHeading(heading) ? heading : null,
            PageHash = hash,
            Text = clean,
            Status = WGGuideReportStatus.Open,
            Created = now,
        });

        return (id, null);
    }

    /// <summary>
    /// Sets a report's status and the reply the player will see, and records who handled it. A blank reply is stored as
    /// none; a long one is cut to <see cref="WGGuideReportRules.MaxReplyLength"/>. False when the status is not one of
    /// <see cref="WGGuideReportStatus.All"/> or no report has this number.
    /// </summary>
    public async Task<bool> DecideAsync(int id, string status, string? reply, Guid? staffUserId, string? staffName)
    {
        if (Array.IndexOf(WGGuideReportStatus.All, status) < 0)
            return false;

        reply = string.IsNullOrWhiteSpace(reply) ? null : reply.Trim();
        if (reply is { Length: > WGGuideReportRules.MaxReplyLength })
            reply = reply[..WGGuideReportRules.MaxReplyLength];

        staffName = string.IsNullOrWhiteSpace(staffName) ? null : staffName.Trim();
        if (staffName is { Length: > 64 })
            staffName = staffName[..64];

        return await _db.DecideGuidebookReportAsync(id, status, reply, staffUserId, staffName, DateTime.UtcNow);
    }

    /// <summary>The player's replies not yet dismissed, oldest first, at most <see cref="WGGuideReportRules.MaxRepliesPerMessage"/>.</summary>
    public async Task<List<WGGuideReportReply>> UnseenRepliesAsync(NetUserId user)
    {
        var reports = await _db.GetGuidebookUnseenRepliesAsync(user.UserId, WGGuideReportRules.MaxRepliesPerMessage);
        return reports
            .Select(r => new WGGuideReportReply { Id = r.Id, Page = r.Page, Status = r.Status, Reply = r.Reply ?? string.Empty })
            .ToList();
    }

    /// <summary>Marks the replies on these reports of the player's as seen and returns how many changed.</summary>
    public Task<int> MarkSeenAsync(NetUserId user, IReadOnlyCollection<int> ids)
    {
        return _db.MarkGuidebookRepliesSeenAsync(user.UserId, ids);
    }

    private async void OnSubmit(WGGuideReportSubmitEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (ev.Page is not { } page || ev.Hash is not { } hash || ev.Text is not { } text)
            return;

        if (!_submitLimit.TryTake(session.UserId, _timing.RealTime))
        {
            Answer(session, new WGGuideReportResultEvent { Page = page, Error = "wg-guidebook-report-error-busy" });
            return;
        }

        try
        {
            var (id, error) = await FileAsync(session.UserId, page, hash, ev.Heading, text);
            Answer(session, new WGGuideReportResultEvent { Page = page, Id = id, Error = error });
        }
        catch (Exception e)
        {
            Log.Error($"Could not store the guidebook report of {session.Name} on {page}: {e}");
            Answer(session, new WGGuideReportResultEvent { Page = page, Error = "wg-guidebook-report-error-failed" });
        }
    }

    private async void OnRepliesRequest(WGGuideReportRepliesRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!_replyLimit.TryTake(session.UserId, _timing.RealTime))
            return;

        try
        {
            var replies = await UnseenRepliesAsync(session.UserId);
            if (replies.Count > 0 && session.Status != SessionStatus.Disconnected)
                RaiseNetworkEvent(new WGGuideReportRepliesEvent { Replies = replies }, session);
        }
        catch (Exception e)
        {
            Log.Error($"Could not read the guidebook report replies of {session.Name}: {e}");
        }
    }

    private async void OnRepliesSeen(WGGuideReportRepliesSeenEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (ev.Ids is not { Count: > 0 } ids || !_replyLimit.TryTake(session.UserId, _timing.RealTime))
            return;

        try
        {
            await MarkSeenAsync(session.UserId, ids.Take(WGGuideReportRules.MaxRepliesPerMessage).ToList());
        }
        catch (Exception e)
        {
            Log.Error($"Could not mark the guidebook report replies of {session.Name} seen: {e}");
        }
    }

    private void Answer(ICommonSession session, WGGuideReportResultEvent ev)
    {
        // The player may have left while the database answered.
        if (session.Status == SessionStatus.Disconnected)
            return;

        RaiseNetworkEvent(ev, session);
    }
}
