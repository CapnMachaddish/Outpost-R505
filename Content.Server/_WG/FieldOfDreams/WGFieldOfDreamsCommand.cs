using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Server.Player;
using Robust.Shared.Console;

namespace Content.Server._WG.FieldOfDreams;

/// <summary>`wgdream send <player> [seconds]` takes a player to the Field of Dreams; `wgdream wake <player>` brings them back.</summary>
[AdminCommand(AdminFlags.Fun)]
public sealed partial class WGFieldOfDreamsCommand : LocalizedEntityCommands
{
    [Dependency] private WGFieldOfDreamsSystem _dreams = default!;
    [Dependency] private IPlayerManager _players = default!;

    public override string Command => "wgdream";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 2 or > 3 || args[0] is not ("send" or "wake")
            || !_players.TryGetSessionByUsername(args[1], out var session) || session.AttachedEntity is not { } mob)
        {
            shell.WriteError(Loc.GetString("cmd-wgdream-help"));
            return;
        }

        if (args[0] == "wake")
        {
            shell.WriteLine(Loc.GetString(_dreams.Release(mob) ? "cmd-wgdream-woken" : "cmd-wgdream-not-there", ("player", args[1])));
            return;
        }

        TimeSpan? time = args.Length == 3 && float.TryParse(args[2], out var seconds) ? TimeSpan.FromSeconds(seconds) : null;
        shell.WriteLine(Loc.GetString(_dreams.Banish(mob, time) ? "cmd-wgdream-sent" : "cmd-wgdream-already", ("player", args[1])));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromOptions(new[] { "send", "wake" }),
            2 => CompletionResult.FromOptions(CompletionHelper.SessionNames(players: _players)),
            _ => CompletionResult.Empty,
        };
    }
}
