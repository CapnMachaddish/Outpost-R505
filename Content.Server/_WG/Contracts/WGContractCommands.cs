using System.Linq;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared._WG.Contracts;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Server.Player;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Contracts;

/// <summary>Posts an offer from a template, reserved for one character if given.</summary>
[AdminCommand(AdminFlags.Fun)]
public sealed partial class ContractPostCommand : LocalizedEntityCommands
{
    [Dependency] private WGContractSystem _contracts = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPlayerLocator _locator = default!;

    public override string Command => "contractpost";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is not (1 or 3) || !_proto.HasIndex<WGContractPrototype>(args[0]))
        {
            shell.WriteError(Loc.GetString("cmd-contractpost-invalid"));
            shell.WriteLine(Help);
            return;
        }

        WGContractHolder? reserved = null;
        if (args.Length == 3 && (reserved = await WGContractCommandHelpers.Find(shell, _players, _locator, _contracts, args[1], args[2])) == null)
            return;

        if (_contracts.PostOffer(args[0], reserved) is not { } contract)
        {
            shell.WriteError(Loc.GetString("cmd-contractpost-failed", ("template", args[0])));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-contractpost-done", ("id", contract.Id), ("title", _contracts.Title(contract)),
            ("reward", contract.Reward)));
        _adminLog.Add(LogType.AdminCommands, LogImpact.Low,
            $"{shell.Player?.Name ?? "Server"} posted contract #{contract.Id} from {args[0]}{(reserved is { } kept ? $" for {kept.Character}" : string.Empty)}");
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(CompletionHelper.PrototypeIDs<WGContractPrototype>(), Loc.GetString("cmd-contractpost-hint")),
            2 => WGContractCommandHelpers.Players(_players, Loc.GetString("cmd-wg_contracts-hint-player")),
            3 => WGContractCommandHelpers.Characters(_players, _contracts, args[1], Loc.GetString("cmd-wg_contracts-hint-character")),
            _ => CompletionResult.Empty,
        };
    }
}

/// <summary>Lists every offer and live contract on the board, with who holds each.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class ContractListCommand : LocalizedEntityCommands
{
    [Dependency] private WGContractSystem _contracts = default!;

    public override string Command => "contractlist";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var all = _contracts.All.OrderBy(c => c.Status).ThenBy(c => c.Id).ToList();
        if (all.Count == 0)
        {
            shell.WriteLine(Loc.GetString("cmd-contractlist-none"));
            return;
        }

        foreach (var contract in all)
        {
            shell.WriteLine(Loc.GetString("cmd-contractlist-entry", ("id", contract.Id), ("status", contract.Status.ToString()),
                ("title", _contracts.Title(contract)), ("reward", contract.Reward),
                ("holder", contract.Character.Length > 0 ? contract.Character : "-")));
        }
    }
}

/// <summary>Sets a character's finished chapters of a story and posts the next; 0 grants an admin story.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class ContractStoryCommand : LocalizedEntityCommands
{
    [Dependency] private WGContractSystem _contracts = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPlayerLocator _locator = default!;

    public override string Command => "contractstory";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is not (2 or 4) || !_proto.TryIndex<WGContractStoryPrototype>(args[0], out var story) || story.Sector
            || !int.TryParse(args[1], out var chapters) || chapters < 0 || chapters > story.Chapters.Count)
        {
            shell.WriteError(Loc.GetString("cmd-contractstory-invalid"));
            shell.WriteLine(Help);
            return;
        }

        WGContractHolder holder;
        if (args.Length == 4)
        {
            if (await WGContractCommandHelpers.Find(shell, _players, _locator, _contracts, args[2], args[3]) is not { } found)
                return;

            holder = found;
        }
        else if (shell.Player?.AttachedEntity is { } mob && _contracts.HolderOf(mob) is { } own)
            holder = own;
        else
        {
            shell.WriteError(Loc.GetString("cmd-contractstory-no-character"));
            return;
        }

        await WGContractCommandHelpers.Load(_contracts, holder);
        if (_contracts.AdminSetStory(holder, story.ID, chapters, shell.Player?.Name ?? "Server") is { } why)
        {
            shell.WriteError(why);
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-contractstory-done", ("story", Loc.GetString(story.Name)), ("chapters", chapters),
            ("count", story.Chapters.Count)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(CompletionHelper.PrototypeIDs<WGContractStoryPrototype>(), Loc.GetString("cmd-contractstory-hint-story")),
            2 => CompletionResult.FromHint(Loc.GetString("cmd-contractstory-hint-chapters")),
            3 => WGContractCommandHelpers.Players(_players, Loc.GetString("cmd-wg_contracts-hint-player")),
            4 => WGContractCommandHelpers.Characters(_players, _contracts, args[2], Loc.GetString("cmd-wg_contracts-hint-character")),
            _ => CompletionResult.Empty,
        };
    }
}
