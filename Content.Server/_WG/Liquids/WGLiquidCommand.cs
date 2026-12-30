using System.Linq;
using Content.Server.Administration;
using Content.Shared._WG.Liquids;
using Content.Shared.Administration;
using Content.Shared.Maps;
using Robust.Shared.Console;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Liquids;

/// <summary>Inspect the local water column and outstanding server work.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class WGLiquidCommand : LocalizedEntityCommands
{
    [Dependency] private WGLiquidNetworkSystem _network = default!;
    [Dependency] private WGLiquidSystem _water = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private WGBasinSystem _pool = default!;
    [Dependency] private WGSeaSpillSystem _sea = default!;
    [Dependency] private WGFloodSystem _flood = default!;
    [Dependency] private TurfSystem _turf = default!;

    public override string Command => "wgliquid";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args is ["sample"])
        {
            _network.StartSample();
            shell.WriteLine(Loc.GetString("cmd-wgliquid-sampling"));
            return;
        }
        shell.WriteLine(Loc.GetString("cmd-wgliquid-work", ("chunks", _network.ActiveChunks),
            ("patches", _sea.Active), ("diluted", _sea.Diluted), ("hulls", _flood.Active), ("queued", _pool.Pending)));
        if (shell.Player?.AttachedEntity is not { } uid || !EntityManager.TryGetComponent<TransformComponent>(uid, out var xform) ||
            xform.GridUid is not { } grid || !EntityManager.TryGetComponent<MapGridComponent>(grid, out var map))
            return;
        var cell = _map.TileIndicesFor(grid, map, xform.Coordinates);
        if (args.Length != 0)
        {
            if (args.Length != 2 || !int.TryParse(args[0], out var x) || !int.TryParse(args[1], out var y))
            {
                shell.WriteError(Help);
                return;
            }
            cell = new Vector2i(x, y);
        }
        if (!_map.TryGetTile(map, cell, out var tile))
            return;

        var column = _water.At(grid, cell, tile);
        if (column.Frozen)
            shell.WriteLine(Loc.GetString("wg-liquids-frozen"));
        var mix = column.Flood ? null : _pool.Contents(grid, cell) ?? _sea.At(grid, cell);
        var material = column.Flood && EntityManager.TryGetComponent<WGFloodComponent>(grid, out var hull)
            ? hull.Reagent : mix == null ? _turf.GetContentTileDefinition(tile).Reagent?.ToString() ?? "-"
            : string.Join(", ", mix.Contents.Select(r => $"{r.Reagent.Prototype} {r.Quantity}u"));
        shell.WriteLine(Loc.GetString("cmd-wgliquid-column", ("cell", cell.ToString()), ("depth", Math.Max(column.Depth, _turf.GetContentTileDefinition(tile).WGBedDepth)),
            ("height", column.Surface), ("contents", material), ("temp", mix?.Temperature.ToString("F1") ?? "-")));
    }
}
