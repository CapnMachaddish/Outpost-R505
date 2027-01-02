using System.Linq;
using Content.Server._WG.Shards;
using Content.Server.Administration;
using Content.Shared._WG.Wolfden.Panel;
using Robust.Shared.Console;

namespace Content.Server._WG.Wolfden.Panel;

/// <summary>Opens the Wolfden panel, on a zone or a page when one is named.</summary>
[AdminCommand(WGDenPanelPermissions.Base)]
public sealed partial class WGDenPanelCommand : LocalizedEntityCommands
{
    [Dependency] private WGDenPanelSystem _panels = default!;
    [Dependency] private WGDenSystem _den = default!;
    [Dependency] private WGShardSystem _shards = default!;

    /// <inheritdoc/>
    public override string Command => WGDenPanelCommands.Panel;

    /// <inheritdoc/>
    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        switch (args)
        {
            case []:
                _panels.Open(player);
                return;
            case [WGDenPanelCommands.People]:
                _panels.Open(player, WGDenPanelPage.People);
                return;
            case [WGDenPanelCommands.Server]:
                _panels.Open(player, WGDenPanelPage.Server);
                return;
            case [var name]:
                if (Find(name, player.AttachedEntity) is { } shard)
                    _panels.Open(player, zone: shard.Id);
                else
                    shell.WriteError(Loc.GetString("cmd-wolfden-no-zone", ("zone", name)));
                return;
            default:
                shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
                shell.WriteLine(Help);
                return;
        }
    }

    /// <summary>The hub, the zone the admin is in, or the only one whose ID begins like that.</summary>
    private WGShard? Find(string name, EntityUid? body)
    {
        switch (name)
        {
            case WGDenPanelCommands.Here:
                return _panels.ZoneAt(body);
            case WGDenPanelCommands.Hub:
                return _den.HubZone;
            default:
                var found = _shards.Shards.Where(shard => $"{shard.Id}".StartsWith(name, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
                return found.Count == 1 ? found[0] : null;
        }
    }

    /// <inheritdoc/>
    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length != 1)
            return CompletionResult.Empty;

        var names = new[] { WGDenPanelCommands.Here, WGDenPanelCommands.Hub, WGDenPanelCommands.People, WGDenPanelCommands.Server };
        return CompletionResult.FromHintOptions(names.Concat(_shards.Shards.Select(shard => $"{shard.Id}"[..8])), Loc.GetString("cmd-wolfden-hint"));
    }
}
