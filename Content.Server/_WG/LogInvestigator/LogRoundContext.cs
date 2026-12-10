using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared._WG.LogInvestigator;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Robust.Shared.Network;

namespace Content.Server._WG.LogInvestigator;

/// <summary>
/// The round a search or report reads: its id, when it began (UTC, after its lobby; null when not recorded) and the
/// players in it by username.
/// </summary>
public sealed record LogRoundContext(int RoundId, DateTime? Start, List<LogPlayer> Players)
{
    /// <summary>
    /// Reads a round, starting on the main thread; null when there is no such round. The current round takes its
    /// start from the game clock and character names from the minds, a past one from its logs and position samples.
    /// </summary>
    public static async Task<LogRoundContext?> LoadAsync(int roundId, IAdminLogManager adminLogs, IServerDbManager db, IEntityManager entities,
        CancellationToken cancel)
    {
        Round round;
        try
        {
            round = await adminLogs.Round(roundId);
        }
        catch (InvalidOperationException)
        {
            // The database's "no such row".
            return null;
        }

        var ticker = entities.System<GameTicker>();
        var current = roundId == ticker.RoundId;

        // The round row's start is the lobby's; the round itself began at its first spawns.
        var began = current && ticker.RunLevel != GameRunLevel.PreRoundLobby
            ? DateTime.UtcNow - ticker.RoundDuration()
            : await db.GetRoundBeganAsync(roundId, cancel);
        var sampledNames = current ? new Dictionary<Guid, string>() : await db.GetRoundCharacterNamesAsync(roundId, cancel);
        var start = began ?? (round.StartDate is { } date ? DateTime.SpecifyKind(date, DateTimeKind.Utc) : null);

        // Character names come from the minds for players still here, otherwise from the last position sample.
        var minds = entities.System<SharedMindSystem>();
        var players = round.Players
            .Select(p => new LogPlayer(p.UserId, p.LastSeenUserName,
                current ? minds.GetCharacterName(new NetUserId(p.UserId)) : sampledNames.GetValueOrDefault(p.UserId)))
            .OrderBy(p => p.Username, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new LogRoundContext(roundId, start, players);
    }
}
