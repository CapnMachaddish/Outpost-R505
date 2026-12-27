using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Client._WG.Audio.InternetSound;

/// <summary>Asks whether to open the link of a song the server sent, by its number (#396).</summary>
[AnyCommand]
public sealed partial class InternetSoundLinkCommand : LocalizedCommands
{
    [Dependency] private IEntityManager _entities = default!;

    public const string Name = "wg_songlink";

    public override string Command => Name;

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1 || !int.TryParse(args[0], out var id)
            || !_entities.TrySystem(out InternetSoundLinkSystem? links)
            || !links.TryGetLink(id, out var title, out var url))
        {
            shell.WriteError(Loc.GetString("cmd-wg_songlink-unknown"));
            return;
        }

        new InternetSoundLinkWindow(title, url).OpenCentered();
    }
}
