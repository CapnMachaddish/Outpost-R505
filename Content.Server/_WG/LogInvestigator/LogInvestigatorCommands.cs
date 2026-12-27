using System.Linq;
using Content.Server._WG.AHelpTickets;
using Content.Server.Administration;
using Content.Server.GameTicking;
using Content.Shared._WG.LogInvestigator;
using Content.Shared.Administration;
using Content.Shared.Mind;
using Robust.Server.Player;
using Robust.Shared.Console;
using Robust.Shared.Network;

namespace Content.Server._WG.LogInvestigator;

/// <summary>
/// wglogs [round N] [player GUID|username]... [entity ID]... [text WORDS...]: opens the log investigator filled in.
/// </summary>
[AdminCommand(AdminFlags.Logs)]
public sealed partial class WGLogsCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private GameTicker _ticker = default!;

    public override string Command => "wglogs";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } admin)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        var query = new LogQuery { RoundId = _ticker.RoundId };
        var players = new List<Guid>();
        var entities = new List<int>();
        for (var i = 0; i + 1 < args.Length; i += 2)
        {
            var value = args[i + 1];
            switch (args[i])
            {
                case "round" when int.TryParse(value, out var round):
                    query.RoundId = round;
                    break;
                case "player" when Guid.TryParse(value, out var guid):
                    players.Add(guid);
                    break;
                case "player" when _players.TryGetUserId(value, out var user):
                    players.Add(user.UserId);
                    break;
                case "entity" when int.TryParse(value.TrimStart('n'), out var entity):
                    entities.Add(entity);
                    break;
                case "text":
                    query.Text = string.Join(' ', args.Skip(i + 1));
                    i = args.Length;
                    break;
                default:
                    shell.WriteError(Loc.GetString("cmd-wglogs-bad-arg", ("arg", args[i]), ("value", value)));
                    return;
            }
        }

        query.Players = players.ToArray();
        query.Entities = entities.ToArray();
        if (!LogInvestigatorEui.TryOpen(admin, query))
            shell.WriteError(Loc.GetString("cmd-wglogs-off"));
    }
}

/// <summary>wginvestigate KEY: opens the investigator on an ahelp ticket, with its encounter report.</summary>
[AdminCommand(AdminFlags.Logs)]
public sealed partial class WGInvestigateCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private AHelpTicketSystem _tickets = default!;
    [Dependency] private SharedMindSystem _minds = default!;

    /// <summary>How long before a ticket opened the investigation looks.</summary>
    private static readonly TimeSpan LookBack = TimeSpan.FromMinutes(15);

    public override string Command => "wginvestigate";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } admin)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        if (args.Length != 1 || !int.TryParse(args[0], out var key)
            || !_tickets.TryGetTicket(key, out var ticket, out var text, out var closed))
        {
            shell.WriteError(Loc.GetString("cmd-wginvestigate-no-ticket"));
            return;
        }

        var players = new List<Guid> { ticket.Player.UserId };
        var notes = new List<string>();
        foreach (var (player, name, said) in NamedPlayers(text))
        {
            if (player == ticket.Player.UserId || players.Contains(player))
                continue;

            players.Add(player);
            notes.Add(Loc.GetString("wg-log-investigator-prefill-named", ("name", name), ("said", said)));
        }

        // The window is clock time, from a while before the ticket opened until it closed; the investigator turns it
        // into round time against the round's own start. An open ticket has no end, so the list stays live.
        var query = new LogQuery
        {
            RoundId = ticket.RoundId,
            Players = players.ToArray(),
            FromUtc = ticket.Opened - LookBack,
            ToUtc = closed,
        };

        if (!LogInvestigatorEui.TryOpen(admin, query, LogReportKind.Encounter, notes))
            shell.WriteError(Loc.GetString("cmd-wglogs-off"));
    }

    /// <summary>
    /// Players of this round, including those who left, whose account name, character name or a capitalised part of
    /// it the text mentions, with the words that matched. A part such as "Hunter" only counts written with its
    /// capital, so ordinary words don't pull in players.
    /// </summary>
    private IEnumerable<(Guid Player, string Name, string Said)> NamedPlayers(IReadOnlyList<string> text)
    {
        var said = string.Join('\n', text);
        foreach (var data in _players.GetAllPlayerData())
        {
            var character = _minds.GetCharacterName(data.UserId);
            var name = character != null ? $"{character} ({data.UserName})" : data.UserName;
            if (Mentions(said, data.UserName))
            {
                yield return (data.UserId.UserId, name, data.UserName);
                continue;
            }

            if (character == null)
                continue;

            if (Mentions(said, character))
            {
                yield return (data.UserId.UserId, name, character);
                continue;
            }

            if (character.Split(' ').FirstOrDefault(part => part.Length >= 4 && char.IsUpper(part[0]) && Mentions(said, part, caseSensitive: true)) is { } matched)
                yield return (data.UserId.UserId, name, matched);
        }
    }

    /// <summary>Whether the text has the name as a whole word, ignoring case unless asked not to.</summary>
    public static bool Mentions(string text, string name, bool caseSensitive = false)
    {
        if (name.Length < 3)
            return false;

        var comparison = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var index = 0;
        while ((index = text.IndexOf(name, index, comparison)) >= 0)
        {
            var before = index == 0 || !char.IsLetterOrDigit(text[index - 1]);
            var end = index + name.Length;
            var after = end >= text.Length || !char.IsLetterOrDigit(text[end]);
            if (before && after)
                return true;

            index = end;
        }

        return false;
    }
}
