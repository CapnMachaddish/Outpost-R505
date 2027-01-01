using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared._WG.MentorHelp;
using Content.Shared.GameTicking;
using Robust.Shared.Configuration;

namespace Content.Server._WG.MentorHelp;

/// <summary>
/// Keeps the stored tickets tidy: closes rows a shutdown or crash left open, and clears transcripts older than
/// <c>wg.mentor.transcript_days</c>. Runs once at startup and again at each round's end.
/// </summary>
public sealed partial class WGMentorHelpRetentionSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private ServerDbEntryManager _serverEntry = default!;

    /// <summary>No ticket stays open this long; one that has was left behind by a server that stopped.</summary>
    private static readonly TimeSpan OrphanAge = TimeSpan.FromDays(1);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(ev => _ = SweepAsync(null));
        _ = SweepAsync(DateTime.UtcNow);
    }

    /// <summary>
    /// Closes left-over tickets and clears old transcripts. With <paramref name="startedAt"/>, this server's own tickets
    /// from before it started are closed too: nothing in memory holds them any more.
    /// </summary>
    public async Task SweepAsync(DateTime? startedAt)
    {
        try
        {
            var now = DateTime.UtcNow;
            var closed = 0;
            if (startedAt is { } started)
                closed += await _db.CloseMentorTicketsOpenBeforeAsync(started, (await _serverEntry.ServerEntity).Id, now);

            closed += await _db.CloseMentorTicketsOpenBeforeAsync(now - OrphanAge, null, now);
            if (closed > 0)
                Log.Info($"Closed {closed} Mentor Help tickets left open by a server that stopped");

            var days = _cfg.GetCVar(MentorHelpCVars.TranscriptDays);
            if (days <= 0)
                return;

            var cleared = await _db.ClearMentorTranscriptsAsync(now - TimeSpan.FromDays(days));
            if (cleared > 0)
                Log.Info($"Cleared the text of {cleared} Mentor Help messages older than {days} days");
        }
        catch (Exception e)
        {
            Log.Error($"Mentor Help retention sweep failed: {e}");
        }
    }
}
