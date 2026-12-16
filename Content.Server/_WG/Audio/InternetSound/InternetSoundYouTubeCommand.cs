using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.Audio.InternetSound;

/// <summary>
/// Shows whether YouTube links are paused after YouTube's bot check, and lifts the pause with "reset".
/// </summary>
[AdminCommand(AdminFlags.Fun)]
public sealed partial class InternetSoundYouTubeCommand : LocalizedEntityCommands
{
    [Dependency] private InternetSoundSystem _internetSound = default!;

    public override string Command => "internetsoundyoutube";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length == 1 && args[0] == "reset")
        {
            _internetSound.ClearYouTubePause();
            shell.WriteLine(Loc.GetString("cmd-internetsoundyoutube-reset"));
            return;
        }

        if (args.Length != 0)
        {
            shell.WriteError(Loc.GetString("cmd-internetsoundyoutube-invalid-args"));
            return;
        }

        var remaining = _internetSound.YouTubePauseRemaining;
        shell.WriteLine(remaining > TimeSpan.Zero
            ? Loc.GetString("cmd-internetsoundyoutube-paused", ("seconds", (int) Math.Ceiling(remaining.TotalSeconds)))
            : Loc.GetString("cmd-internetsoundyoutube-open"));
        shell.WriteLine(Loc.GetString(_internetSound.YouTubeCookiesAvailable
            ? "cmd-internetsoundyoutube-cookies"
            : "cmd-internetsoundyoutube-no-cookies"));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(new[] { "reset" }, Loc.GetString("cmd-internetsoundyoutube-hint"))
            : CompletionResult.Empty;
    }
}
