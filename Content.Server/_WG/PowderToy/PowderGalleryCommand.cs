using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.PowderToy;

/// <summary>Removes a creation from the gallery or puts it back, by the id in the WGPowderToy admin log.</summary>
[AdminCommand(AdminFlags.Moderator)]
public sealed partial class PowderGalleryCommand : LocalizedEntityCommands
{
    [Dependency] private PowderGallerySystem _gallery = default!;

    public override string Command => "powdergallery";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 2 || args[0] is not ("remove" or "restore") || !int.TryParse(args[1], out var id))
        {
            shell.WriteError(Help);
            return;
        }

        var removed = args[0] == "remove";
        var found = await _gallery.SetRemoved(id, removed, shell.Player?.Name ?? "Server");
        shell.WriteLine(Loc.GetString(!found ? "cmd-powdergallery-unknown" : removed ? "cmd-powdergallery-removed" : "cmd-powdergallery-restored",
            ("id", id)));
    }
}
