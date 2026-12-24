using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.RaceSkrell.Chronicle;

/// <summary>Prints every chronicle page a player's characters have written.</summary>
[AdminCommand(AdminFlags.Moderator)]
public sealed partial class WGChronicleCommand : LocalizedEntityCommands
{
    [Dependency] private ILogManager _log = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private WGChronicleSystem _chronicle = default!;

    public override string Command => "chronicle";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Help);
            return;
        }

        // Nothing above an async void catches for it.
        try
        {
            if (await _locator.LookupIdByNameOrIdAsync(args[0]) is not { } located)
            {
                shell.WriteError(Loc.GetString("cmd-chronicle-unknown", ("player", args[0])));
                return;
            }

            var pages = await _chronicle.GetStaffPages(located.UserId);
            shell.WriteLine(Loc.GetString("cmd-chronicle-header", ("player", located.Username), ("count", pages.Count)));
            foreach (var page in pages)
            {
                shell.WriteLine(Loc.GetString("cmd-chronicle-page",
                    ("id", page.Id), ("character", page.Character), ("round", page.Round), ("time", page.Time.ToString("u")),
                    ("text", page.Text), ("signatures", page.Signatures.Replace("\n", ", "))));
            }
        }
        catch (Exception e)
        {
            _log.GetSawmill("wg.chronicle").Error($"chronicle {args[0]} failed: {e}");
            shell.WriteError(Loc.GetString("cmd-chronicle-failed"));
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("cmd-chronicle-hint-player"))
            : CompletionResult.Empty;
    }
}

/// <summary>Deletes one chronicle page by its number, which <c>chronicle</c> and the admin log give.</summary>
[AdminCommand(AdminFlags.Moderator)]
public sealed partial class WGChronicleRemoveCommand : LocalizedEntityCommands
{
    [Dependency] private ILogManager _log = default!;
    [Dependency] private WGChronicleSystem _chronicle = default!;

    public override string Command => "chronicleremove";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1 || !int.TryParse(args[0], out var id))
        {
            shell.WriteError(Help);
            return;
        }

        try
        {
            var removed = await _chronicle.RemovePage(id, shell.Player?.Name ?? "Server");
            shell.WriteLine(Loc.GetString(removed ? "cmd-chronicleremove-done" : "cmd-chronicleremove-unknown", ("id", id)));
        }
        catch (Exception e)
        {
            _log.GetSawmill("wg.chronicle").Error($"chronicleremove {id} failed: {e}");
            shell.WriteError(Loc.GetString("cmd-chronicle-failed"));
        }
    }
}
