using Robust.Shared.Console;

namespace Content.Client._WG.Inspector;

/// <summary>
/// Opens the Inspector on an entity. Debug and VarEdit admins only, via <c>clientCommandPerms.yml</c>; the server checks
/// the flags on every request.
/// </summary>
public sealed partial class WGInspectCommand : LocalizedEntityCommands
{
    [Dependency] private WGInspectorSystem _inspector = default!;

    public override string Command => "inspect";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1 || !NetEntity.TryParse(args[0], out var entity))
        {
            shell.WriteError(Loc.GetString("cmd-inspect-help", ("command", Command)));
            return;
        }

        _inspector.Open(entity);
    }
}
