using System.Linq;
using Content.Server.Administration;
using Content.Server.Database;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.Dials;

/// <summary>Lists the dials, turns them, and shows and undoes what was changed.</summary>
[AdminCommand(AdminFlags.Server)]
public sealed partial class WGDialCommand : LocalizedEntityCommands
{
    [Dependency] private WGDialSystem _dials = default!;

    private const int HistoryLength = 20;

    private const string SubList = "list";
    private const string SubShow = "show";
    private const string SubSet = "set";
    private const string SubReset = "reset";
    private const string SubHistory = "history";
    private const string SubUndo = "undo";

    private static readonly string[] Subcommands = { SubList, SubShow, SubSet, SubReset, SubHistory, SubUndo };

    /// <inheritdoc/>
    public override string Command => "wgdial";

    /// <inheritdoc/>
    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var by = shell.Player?.Name ?? Loc.GetString("cmd-wgdial-server");
        try
        {
            switch (args)
            {
                case [SubList]:
                    List(shell, null);
                    return;
                case [SubList, var group]:
                    List(shell, group);
                    return;
                case [SubShow, var id]:
                    Show(shell, id);
                    return;
                case [SubSet, var id, var value]:
                    Report(shell, await _dials.Change(new (string, string?)[] { (id, value) }, by));
                    return;
                case [SubReset, var id]:
                    Report(shell, await _dials.Change(new (string, string?)[] { (id, null) }, by));
                    return;
                case [SubHistory]:
                    History(shell, await _dials.History(null, null, HistoryLength));
                    return;
                case [SubHistory, var id]:
                    History(shell, await _dials.History(id, null, HistoryLength));
                    return;
                case [SubUndo, var number] when int.TryParse(number, out var change):
                    if (await _dials.Undo(change, by) is { } undone)
                        Report(shell, undone);
                    else
                        shell.WriteError(Loc.GetString("cmd-wgdial-no-change", ("id", change)));
                    return;
                default:
                    shell.WriteError(Loc.GetString("cmd-wgdial-invalid-args"));
                    shell.WriteLine(Help);
                    return;
            }
        }
        catch (Exception e)
        {
            Logger.GetSawmill("system.dials").Error($"{Command} failed: {e}");
            shell.WriteError(Loc.GetString("cmd-wgdial-failed", ("error", e.Message)));
        }
    }

    private void List(IConsoleShell shell, string? group)
    {
        var any = false;
        foreach (var dial in _dials.Dials.Values.Where(dial => group == null || dial.About.Group.Equals(group, StringComparison.OrdinalIgnoreCase)))
        {
            any = true;
            shell.WriteLine(Loc.GetString("cmd-wgdial-row", ("dial", dial.Id), ("value", dial.Value), ("changed", dial.Setting != null)));
        }

        if (!any)
            shell.WriteLine(Loc.GetString("cmd-wgdial-none"));
    }

    private void Show(IConsoleShell shell, string id)
    {
        if (!_dials.Dials.TryGetValue(id, out var dial))
        {
            shell.WriteError(Loc.GetString("wg-dial-refused-unknown", ("dial", id)));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-wgdial-show",
            ("name", dial.Row is { } row ? $"{row.Name}: {dial.Name}" : dial.Name),
            ("help", dial.Help),
            ("value", dial.Value),
            ("default", dial.Default),
            ("effect", dial.Effect)));
    }

    private void Report(IConsoleShell shell, WGDialResult result)
    {
        foreach (var (_, refusal) in result.Refusals)
        {
            shell.WriteError(refusal);
        }

        if (!result.Ok)
            return;

        if (result.Again > 0)
            shell.WriteLine(Loc.GetString("cmd-wgdial-again"));
        else if (result.Changes.Count == 0)
            shell.WriteLine(Loc.GetString("cmd-wgdial-same"));
        History(shell, result.Changes);
    }

    private void History(IConsoleShell shell, IReadOnlyList<WolfgateDialChange> changes)
    {
        var standard = Loc.GetString("wg-dial-default");
        foreach (var change in changes)
        {
            shell.WriteLine(Loc.GetString("cmd-wgdial-change",
                ("id", change.Id),
                ("at", change.ChangedAt.ToString("yyyy-MM-dd HH:mm")),
                ("by", change.ChangedBy),
                ("dial", change.Dial),
                ("old", change.OldValue ?? standard),
                ("new", change.NewValue ?? standard)));
        }
    }

    /// <inheritdoc/>
    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args switch
        {
            [_] => CompletionResult.FromHintOptions(Subcommands, Loc.GetString("cmd-wgdial-hint-sub")),
            [SubList, _] => CompletionResult.FromHintOptions(_dials.Dials.Values.Select(dial => dial.About.Group).Distinct(), Loc.GetString("cmd-wgdial-hint-group")),
            [SubShow or SubSet or SubReset or SubHistory, _] => CompletionResult.FromHintOptions(_dials.Dials.Keys, Loc.GetString("cmd-wgdial-hint-dial")),
            [SubSet, var id, _] when _dials.Dials.TryGetValue(id, out var dial) => dial.Kind switch
            {
                "choice" => CompletionResult.FromHintOptions(dial.Choices!, dial.Value),
                "bool" => CompletionResult.FromHintOptions(new[] { "true", "false" }, dial.Value),
                _ => CompletionResult.FromHint(dial.Value),
            },
            [SubUndo, _] => CompletionResult.FromHint(Loc.GetString("cmd-wgdial-hint-change")),
            _ => CompletionResult.Empty,
        };
    }
}
