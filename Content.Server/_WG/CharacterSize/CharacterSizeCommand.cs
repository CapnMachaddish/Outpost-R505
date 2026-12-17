using Content.Server.Administration;
using Content.Shared._WG.BodyRig;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.CharacterSize;

/// <summary>Inspects fitted measurements by network entity ID.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class CharacterSizeCommand : LocalizedEntityCommands
{
    [Dependency] private BodyRigShapeSystem _shape = default!;

    public override string Command => "wgsize";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1 || !NetEntity.TryParse(args[0], out var net) || !EntityManager.TryGetEntity(net, out var uid))
        {
            shell.WriteError(Help);
            return;
        }

        var size = _shape.Metrics(uid.Value);
        shell.WriteLine(Loc.GetString("cmd-wgsize-result", ("measurements", _shape.Measurements(uid.Value)),
            ("area", MathF.Round(size.Area * 100)), ("bulk", MathF.Round(size.Bulk * 100)),
            ("width", MathF.Round(size.Width * 100)), ("mass", MathF.Round(size.Mass, 2))));
    }
}
