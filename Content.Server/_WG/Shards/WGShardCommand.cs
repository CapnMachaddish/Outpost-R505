using System.Linq;
using System.Numerics;
using Content.Server._WG.Shards.Load;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared._WG.Administration;
using Content.Shared._WG.Shards;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Shared.Configuration;
using Robust.Shared.Console;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Shards;

/// <summary>Lists zones, makes, stores, wakes and deletes them by hand, and measures what a trip to disk costs.</summary>
[AdminCommand(AdminFlags.Server | AdminFlags.Mapping)]
public sealed partial class WGShardCommand : LocalizedEntityCommands
{
    [Dependency] private WGShardSystem _shards = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private WGShardLoadSystem _load = default!;

    private const string SubList = "list";
    private const string SubMake = "make";
    private const string SubStore = "store";
    private const string SubWake = "wake";
    private const string SubBlink = "blink";
    private const string SubTp = "tp";
    private const string SubTrips = "trips";
    private const string SubDelete = "delete";
    private const string SubFiles = "files";
    private const string SubRewind = "rewind";
    private const string SubLoad = "load";
    private const string SubStrain = "strain";

    /// <summary>Minutes a strain lasts if nothing else is said.</summary>
    private const float StrainMinutes = 5;

    private static readonly string[] Subcommands =
    {
        SubList, SubMake, SubStore, SubWake, SubBlink, SubTp, SubTrips, SubDelete, SubFiles, SubRewind, SubLoad, SubStrain,
    };

    /// <inheritdoc/>
    public override string Command => WolfgateAdminCommands.Shard;

    /// <inheritdoc/>
    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (!_cfg.GetCVar(WGShardCVars.Enabled))
        {
            shell.WriteError(Loc.GetString("cmd-wgshard-disabled"));
            return;
        }

        switch (args)
        {
            case [SubList]:
                List(shell);
                return;
            case [SubLoad]:
                ShowLoad(shell);
                return;
            case [SubStrain, var text] when float.TryParse(text, out var ms) && ms >= 0:
                Strain(shell, ms, StrainMinutes);
                return;
            case [SubStrain, var text, var time] when float.TryParse(text, out var ms) && ms >= 0 && float.TryParse(time, out var minutes) && minutes is > 0 and <= 1440:
                Strain(shell, ms, minutes);
                return;
            case [SubMake, var kind]:
                MakeOne(shell, kind, Random.Shared.Next());
                return;
            case [SubMake, var kind, var number] when int.TryParse(number, out var seed):
                MakeOne(shell, kind, seed);
                return;
            case [SubStore or SubWake or SubBlink or SubTp or SubDelete, var id]:
                if (TryFind(shell, id, out var shard))
                    Act(shell, args[0], shard);
                return;
            case [SubFiles, var id]:
                if (TryFind(shell, id, out var kept))
                    ListFiles(shell, kept);
                return;
            case [SubRewind, var id, var file]:
                if (TryFind(shell, id, out var older))
                    Rewind(shell, older, file);
                return;
            case [SubTrips, var id, var number] when int.TryParse(number, out var trips) && trips > 0:
                if (TryFind(shell, id, out var traveller))
                    Travel(shell, traveller, trips);
                return;
            default:
                shell.WriteError(Loc.GetString("cmd-wgshard-invalid-args"));
                shell.WriteLine(Help);
                return;
        }
    }

    private void ListFiles(IConsoleShell shell, WGShard shard)
    {
        foreach (var file in _shards.FilesOf(shard))
        {
            shell.WriteLine(Loc.GetString(file == shard.File ? "cmd-wgshard-file-counts" : "cmd-wgshard-file", ("file", file)));
        }
    }

    private void Rewind(IConsoleShell shell, WGShard shard, string file)
    {
        if (!_shards.Rewind(shard, file))
        {
            shell.WriteError(Loc.GetString("cmd-wgshard-rewind-refused", ("id", Short(shard)), ("state", $"{shard.State}"), ("file", file)));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-wgshard-rewound", ("id", Short(shard)), ("file", file)));
        Note(shell, $"{SubRewind} to {file}", shard);
    }

    private void List(IConsoleShell shell)
    {
        if (!_shards.Listed)
        {
            shell.WriteLine(Loc.GetString("cmd-wgshard-unlisted"));
            return;
        }

        if (_shards.Shards.Count == 0)
        {
            shell.WriteLine(Loc.GetString("cmd-wgshard-empty"));
            return;
        }

        foreach (var shard in _shards.Shards)
        {
            shell.WriteLine(Loc.GetString("cmd-wgshard-row",
                ("id", Short(shard)),
                ("kind", shard.Kind.Id),
                ("state", $"{shard.State}"),
                ("things", shard.Things),
                ("files", shard.Files.Count),
                ("fault", shard.Fault ?? Loc.GetString("cmd-wgshard-row-none"))));
        }
    }

    private void ShowLoad(IConsoleShell shell)
    {
        shell.WriteLine(Loc.GetString("cmd-wgshard-load",
            ("step", $"{_load.Step}"),
            ("own", $"{_load.Own}"),
            ("asked", $"{_load.Asked}"),
            ("ms", $"{_load.TickMs:0.0}"),
            ("free", _load.FreeGb is { } free ? $"{free:0.0}" : "?"),
            ("strain", $"{_load.StrainMs:0.#}")));
    }

    private void Strain(IConsoleShell shell, float ms, float minutes)
    {
        var (most, lasts) = _load.Strain(ms, TimeSpan.FromMinutes(minutes));
        _adminLogger.Add(LogType.AdminCommands, LogImpact.High, $"{shell.Player?.Name ?? "Server"} makes every tick take {most} ms longer for {lasts.TotalMinutes:0.###} minutes");
        shell.WriteLine(Loc.GetString("cmd-wgshard-strained", ("ms", $"{most:0.#}"), ("minutes", $"{lasts.TotalMinutes:0.###}")));
        ShowLoad(shell);
    }

    private void MakeOne(IConsoleShell shell, string kind, int seed)
    {
        if (!_proto.HasIndex<WGShardKindPrototype>(kind))
        {
            shell.WriteError(Loc.GetString("cmd-wgshard-unknown-kind", ("kind", kind)));
            return;
        }

        var shard = _shards.Create(kind, seed);
        shell.WriteLine(Loc.GetString("cmd-wgshard-made", ("id", Short(shard)), ("kind", kind), ("seed", seed)));
        Note(shell, SubMake, shard);
    }

    private void Act(IConsoleShell shell, string what, WGShard shard)
    {
        var done = true;
        switch (what)
        {
            case SubStore:
                done = _shards.Store(shard);
                break;
            case SubWake:
                _shards.Wake(shard);
                break;
            case SubBlink:
                done = _shards.Blink(shard);
                break;
            case SubDelete:
                _shards.Delete(shard);
                break;
            case SubTp:
                done = shard.State == WGShardState.Awake && shell.Player?.AttachedEntity is not null;
                if (done)
                    _transform.SetCoordinates(shell.Player!.AttachedEntity!.Value, new EntityCoordinates(shard.Map!.Value, Vector2.Zero));
                break;
        }

        if (!done)
        {
            shell.WriteError(Loc.GetString("cmd-wgshard-refused", ("id", Short(shard)), ("state", $"{shard.State}")));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-wgshard-done", ("id", Short(shard)), ("state", $"{shard.State}")));
        Note(shell, what, shard);
    }

    private void Travel(IConsoleShell shell, WGShard shard, int trips)
    {
        var started = _shards.Travel(shard, trips, (travelled, trip) =>
        {
            foreach (var phase in new[] { WGShardPhase.Save, WGShardPhase.Delete, WGShardPhase.Load })
            {
                shell.WriteLine(Loc.GetString("cmd-wgshard-trip", ("trip", trip), ("phase", $"{phase}"), ("cost", $"{travelled.Work[phase]}")));
            }
        });

        if (!started)
        {
            shell.WriteError(Loc.GetString("cmd-wgshard-refused", ("id", Short(shard)), ("state", $"{shard.State}")));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-wgshard-trips-started", ("id", Short(shard)), ("trips", trips)));
        Note(shell, SubTrips, shard);
    }

    /// <summary>The zones whose id starts like this, two at most.</summary>
    private List<WGShard> Find(string start)
    {
        return _shards.Shards.Where(s => $"{s.Id}".StartsWith(start, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
    }

    /// <summary>Finds a zone by the start of its id.</summary>
    private bool TryFind(IConsoleShell shell, string start, out WGShard shard)
    {
        var found = Find(start);
        shard = found.FirstOrDefault()!;
        if (found.Count == 1)
            return true;

        shell.WriteError(Loc.GetString("cmd-wgshard-unknown", ("id", start), ("count", found.Count)));
        return false;
    }

    private void Note(IConsoleShell shell, string what, WGShard shard)
    {
        _adminLogger.Add(LogType.AdminCommands, LogImpact.High, $"{shell.Player?.Name ?? "Server"} used {Command} {what} on {shard.ToString()}");
    }

    private static string Short(WGShard shard) => $"{shard.Id}"[..8];

    /// <inheritdoc/>
    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args switch
        {
            [_] => CompletionResult.FromHintOptions(Subcommands, Loc.GetString("cmd-wgshard-hint-sub")),
            [SubMake, _] => CompletionResult.FromHintOptions(
                _proto.EnumeratePrototypes<WGShardKindPrototype>().Select(kind => kind.ID).Order(), Loc.GetString("cmd-wgshard-hint-kind")),
            [SubStrain, _] => CompletionResult.FromHint(Loc.GetString("cmd-wgshard-hint-ms")),
            [SubStrain, _, _] => CompletionResult.FromHint(Loc.GetString("cmd-wgshard-hint-minutes")),
            [SubMake, _, _] => CompletionResult.FromHint(Loc.GetString("cmd-wgshard-hint-seed")),
            [SubTrips, _, _] => CompletionResult.FromHint(Loc.GetString("cmd-wgshard-hint-trips")),
            [SubRewind, var id, _] => CompletionResult.FromHintOptions(
                Find(id) is [var one] ? _shards.FilesOf(one) : Array.Empty<string>(), Loc.GetString("cmd-wgshard-hint-file")),
            [SubStore or SubWake or SubBlink or SubTp or SubTrips or SubDelete or SubFiles or SubRewind, _] => CompletionResult.FromHintOptions(
                _shards.Shards.Select(Short).Order(), Loc.GetString("cmd-wgshard-hint-id")),
            _ => CompletionResult.Empty,
        };
    }
}
