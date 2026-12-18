using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.ChatFormatting;

/// <summary>Stops a player from colouring their chat, or lets them again; it lasts across rounds.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class WGChatStyleBlockCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private WGChatStyleBlockSystem _blocks = default!;

    public override string Command => "chatstyleblock";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var blocked = true;
        if (args.Length is < 1 or > 2 || args.Length == 2 && !bool.TryParse(args[1], out blocked))
        {
            shell.WriteError(Loc.GetString("cmd-chatstyleblock-invalid-args"));
            shell.WriteLine(Help);
            return;
        }

        try
        {
            var found = await _locator.LookupIdByNameOrIdAsync(args[0]);
            if (found == null || !await _blocks.SetBlocked(found.UserId, blocked, shell.Player?.Name ?? "Server"))
            {
                shell.WriteError(Loc.GetString("cmd-chatstyleblock-unknown", ("player", args[0])));
                return;
            }

            shell.WriteLine(Loc.GetString(blocked ? "cmd-chatstyleblock-blocked" : "cmd-chatstyleblock-unblocked",
                ("player", found.Username)));
        }
        catch (Exception e)
        {
            Logger.GetSawmill("wg.chat").Error($"Setting the chat style block of {args[0]} failed: {e}");
            shell.WriteError(Loc.GetString("cmd-chatstyleblock-failed"));
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("cmd-chatstyleblock-hint-player")),
            2 => CompletionResult.FromHintOptions(CompletionHelper.Booleans, Loc.GetString("cmd-chatstyleblock-hint-blocked")),
            _ => CompletionResult.Empty,
        };
    }
}
