using System.Linq;
using Content.Server.Administration;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Rests;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Rests;

/// <summary>
/// `wgrest place` adds the Rests a map lacks, `where` lists them, `set (pocket)` chooses what the nearest unvisited
/// Rest opens on.
/// </summary>
[AdminCommand(AdminFlags.Mapping)]
public sealed partial class WGRestCommand : LocalizedEntityCommands
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGRestSystem _rests = default!;

    public override string Command => "wgrest";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length == 2 && args[0] == "set")
        {
            Set(shell, args[1]);
            return;
        }

        if (args.Length != 1 || args[0] is not ("place" or "where"))
        {
            shell.WriteError(Loc.GetString("cmd-wgrest-help"));
            return;
        }

        var fields = EntityManager.EntityQueryEnumerator<WGLatticeFieldComponent>();
        while (fields.MoveNext(out var map, out _))
        {
            if (args[0] == "place")
                shell.WriteLine(Loc.GetString("cmd-wgrest-placed", ("count", _rests.PlaceMissing(map))));

            foreach (var (uid, position, radius) in _rests.RestsOn(map, true))
            {
                var kind = EntityManager.GetComponentOrNull<WGRestComponent>(uid)?.Kind?.Id ?? "-";
                shell.WriteLine(Loc.GetString("cmd-wgrest-at", ("position", position.ToString()), ("radius", (int) radius),
                    ("pocket", kind), ("open", _rests.IsOpen(uid))));
            }
        }
    }

    /// <summary>Points the Rest nearest the caller at a pocket of the caller's choosing.</summary>
    private void Set(IConsoleShell shell, string pocket)
    {
        if (!_proto.HasIndex<WGPocketPrototype>(pocket))
        {
            shell.WriteError(Loc.GetString("cmd-wgrest-set-unknown", ("pocket", pocket)));
            return;
        }

        if (shell.Player?.AttachedEntity is not { } caller
            || EntityManager.GetComponent<TransformComponent>(caller).MapUid is not { } map
            || _rests.Nearest(map, _transform.GetWorldPosition(caller)) is not { } nearest)
        {
            shell.WriteError(Loc.GetString("cmd-wgrest-set-none"));
            return;
        }

        if (!_rests.TrySetKind(nearest.Uid, pocket))
        {
            shell.WriteError(Loc.GetString("cmd-wgrest-set-open"));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-wgrest-set-done", ("position", nearest.Position.ToString()), ("pocket", pocket)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromOptions(new[] { "place", "where", "set" }),
            2 when args[0] == "set" => CompletionResult.FromOptions(
                _proto.EnumeratePrototypes<WGPocketPrototype>().Select(kind => kind.ID).Order()),
            _ => CompletionResult.Empty,
        };
    }
}
