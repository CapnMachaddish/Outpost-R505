using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared._WG.Contracts;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Server.Player;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Contracts;

/// <summary>Finds the character a contracts command acts on: a player online or off, and a character name or "-" for whoever they play now.</summary>
internal static class WGContractCommandHelpers
{
    public const string Current = "-";

    public static async Task<WGContractHolder?> Find(IConsoleShell shell, IPlayerManager players, IPlayerLocator locator,
        WGContractSystem contracts, string player, string character)
    {
        if (players.TryGetSessionByUsername(player, out var session))
        {
            if (character != Current)
                return new WGContractHolder(session.UserId, character);

            if (session.AttachedEntity is { } mob && contracts.HolderOf(mob) is { } holder)
                return holder;

            shell.WriteError(Loc.GetString("cmd-wg_contracts-no-character", ("player", player)));
            return null;
        }

        if (character == Current)
        {
            shell.WriteError(Loc.GetString("cmd-wg_contracts-offline-needs-name", ("player", player)));
            return null;
        }

        if (await locator.LookupIdByNameOrIdAsync(player) is not { } located)
        {
            shell.WriteError(Loc.GetString("cmd-wg_contracts-no-player", ("player", player)));
            return null;
        }

        return new WGContractHolder(located.UserId, character);
    }

    /// <summary>Reads a character's stored standing and stories now, for a change that sets a value.</summary>
    public static async Task Load(WGContractSystem contracts, WGContractHolder holder)
    {
        await contracts.LoadStanding(holder);
        await contracts.LoadStories(holder);
    }

    /// <summary>Completes a player's name from those connected.</summary>
    public static CompletionResult Players(IPlayerManager players, string hint)
    {
        return CompletionResult.FromHintOptions(players.Sessions.Select(s => s.Name).OrderBy(n => n), hint);
    }

    /// <summary>Completes a character: "-", or the one the player plays now.</summary>
    public static CompletionResult Characters(IPlayerManager players, WGContractSystem contracts, string player, string hint)
    {
        var options = new List<string> { Current };
        if (players.TryGetSessionByUsername(player, out var session) && session.AttachedEntity is { } mob
            && contracts.HolderOf(mob) is { } holder)
            options.Add(holder.Character);

        return CompletionResult.FromHintOptions(options, hint);
    }

    /// <summary>Completes a contractor's id.</summary>
    public static CompletionResult Contractors()
    {
        return CompletionResult.FromHintOptions(CompletionHelper.PrototypeIDs<WGContractorPrototype>(),
            Loc.GetString("cmd-wg_contracts-hint-contractor"));
    }
}

/// <summary>Opens the admin contracts window.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class WGContractsCommand : LocalizedEntityCommands
{
    [Dependency] private WGContractAdminSystem _admin = default!;

    public override string Command => "wg_contracts";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteLine(Help);
            return;
        }

        _admin.Open(player);
    }
}

/// <summary>Shows, sets or moves a character's standing with the contractors.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class ContractStandingCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private WGContractSystem _contracts = default!;

    public override string Command => "contractstanding";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is not (2 or 5) || args.Length == 5 && (args[3] is not ("set" or "add") || !int.TryParse(args[4], out _)))
        {
            shell.WriteError(Help);
            return;
        }

        if (await WGContractCommandHelpers.Find(shell, _players, _locator, _contracts, args[0], args[1]) is not { } holder)
            return;

        await WGContractCommandHelpers.Load(_contracts, holder);
        if (args.Length == 5)
        {
            var points = int.Parse(args[4]);
            var admin = shell.Player?.Name ?? "Server";
            var why = args[3] == "set"
                ? _contracts.AdminSetStanding(holder, args[2], points, admin)
                : _contracts.AdminAddStanding(holder, args[2], points, admin);
            if (why != null)
            {
                shell.WriteError(why);
                return;
            }
        }

        shell.WriteLine(Loc.GetString("cmd-contractstanding-header", ("character", holder.Character), ("loaded", _contracts.StandingLoaded(holder))));
        var any = false;
        foreach (var contractor in _proto.EnumeratePrototypes<WGContractorPrototype>().OrderBy(c => c.ID))
        {
            var points = _contracts.Standing(holder, contractor.ID);
            var favours = _contracts.Favours(holder, contractor.ID);
            if (points == 0 && favours == 0)
                continue;

            any = true;
            shell.WriteLine(Loc.GetString("cmd-contractstanding-entry", ("contractor", contractor.ID), ("points", points),
                ("rank", Loc.GetString(_contracts.RankName(_contracts.RankOf(points)))), ("favours", favours)));
        }

        if (!any)
            shell.WriteLine(Loc.GetString("cmd-contractstanding-none"));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => WGContractCommandHelpers.Players(_players, Loc.GetString("cmd-wg_contracts-hint-player")),
            2 => WGContractCommandHelpers.Characters(_players, _contracts, args[0], Loc.GetString("cmd-wg_contracts-hint-character")),
            3 => WGContractCommandHelpers.Contractors(),
            4 => CompletionResult.FromHintOptions(new[] { "set", "add" }, Loc.GetString("cmd-contractstanding-hint-mode")),
            5 => CompletionResult.FromHint(Loc.GetString("cmd-contractstanding-hint-points")),
            _ => CompletionResult.Empty,
        };
    }
}

/// <summary>Sets how many favours a contractor owes a character.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class ContractFavoursCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private WGContractSystem _contracts = default!;

    public override string Command => "contractfavours";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 4 || !int.TryParse(args[3], out var count))
        {
            shell.WriteError(Help);
            return;
        }

        if (await WGContractCommandHelpers.Find(shell, _players, _locator, _contracts, args[0], args[1]) is not { } holder)
            return;

        await WGContractCommandHelpers.Load(_contracts, holder);
        if (_contracts.AdminSetFavours(holder, args[2], count, shell.Player?.Name ?? "Server") is { } why)
        {
            shell.WriteError(why);
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-contractfavours-done", ("character", holder.Character), ("contractor", args[2]),
            ("count", _contracts.Favours(holder, args[2]))));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => WGContractCommandHelpers.Players(_players, Loc.GetString("cmd-wg_contracts-hint-player")),
            2 => WGContractCommandHelpers.Characters(_players, _contracts, args[0], Loc.GetString("cmd-wg_contracts-hint-character")),
            3 => WGContractCommandHelpers.Contractors(),
            4 => CompletionResult.FromHint(Loc.GetString("cmd-contractfavours-hint-count")),
            _ => CompletionResult.Empty,
        };
    }
}

/// <summary>Runs a sector event: lists them, starts one at a chapter, moves one on, or stops it.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class ContractSectorCommand : LocalizedEntityCommands
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private WGContractSystem _contracts = default!;

    public override string Command => "contractsector";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        switch (args)
        {
            case ["list"]:
                var running = _contracts.SectorStories.ToDictionary(s => s.Story);
                foreach (var story in _proto.EnumeratePrototypes<WGContractStoryPrototype>().Where(s => s.Sector))
                {
                    shell.WriteLine(running.TryGetValue(story.ID, out var run)
                        ? Loc.GetString("cmd-contractsector-running", ("id", story.ID), ("chapter", run.Chapter + 1),
                            ("count", story.Chapters.Count), ("done", run.Completions), ("people", run.Participants))
                        : Loc.GetString("cmd-contractsector-idle", ("id", story.ID), ("count", story.Chapters.Count)));
                }

                return;
            case ["start", var id, ..] when args.Length <= 3:
                var chapter = 0;
                if (args.Length == 3)
                {
                    if (!int.TryParse(args[2], out var asked))
                    {
                        shell.WriteError(Help);
                        return;
                    }

                    chapter = asked - 1;
                }

                Report(shell, _contracts.StartSectorStory(id, chapter));
                break;
            case ["advance", var id]:
                Report(shell, _contracts.AdvanceSectorStory(id));
                break;
            case ["stop", var id]:
                Report(shell, _contracts.StopSectorStory(id));
                break;
            default:
                shell.WriteError(Help);
                return;
        }

        _adminLog.Add(LogType.AdminCommands, LogImpact.Medium, $"{shell.Player?.Name ?? "Server"} ran contractsector {argStr}");
    }

    private void Report(IConsoleShell shell, bool done)
    {
        if (done)
            shell.WriteLine(Loc.GetString("wg-contract-admin-done"));
        else
            shell.WriteError(Loc.GetString("cmd-contractsector-failed"));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(new[] { "list", "start", "advance", "stop" }, Loc.GetString("cmd-contractsector-hint-action")),
            2 when args[0] != "list" => CompletionResult.FromHintOptions(
                _proto.EnumeratePrototypes<WGContractStoryPrototype>().Where(s => s.Sector).Select(s => s.ID),
                Loc.GetString("cmd-contractsector-hint-story")),
            3 when args[0] == "start" => CompletionResult.FromHint(Loc.GetString("cmd-contractsector-hint-chapter")),
            _ => CompletionResult.Empty,
        };
    }
}

/// <summary>Picks the contractor short of hands this shift, or the station holding its sale day.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class ContractShiftCommand : LocalizedEntityCommands
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private WGContractSystem _contracts = default!;

    public override string Command => "contractshift";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length == 0)
        {
            shell.WriteLine(Loc.GetString("cmd-contractshift-now", ("short", _contracts.ShortHanded ?? "-"), ("sale", _contracts.SaleDay ?? "-")));
            return;
        }

        if (args.Length != 2 || args[0] is not ("shorthanded" or "saleday") || !_proto.HasIndex<WGContractorPrototype>(args[1]))
        {
            shell.WriteError(Help);
            return;
        }

        if (args[0] == "shorthanded")
            _contracts.SetShortHanded(args[1]);
        else
            _contracts.SetSaleDay(args[1]);

        _adminLog.Add(LogType.AdminCommands, LogImpact.Low, $"{shell.Player?.Name ?? "Server"} ran contractshift {argStr}");

        shell.WriteLine(Loc.GetString("cmd-contractshift-now", ("short", _contracts.ShortHanded ?? "-"), ("sale", _contracts.SaleDay ?? "-")));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(new[] { "shorthanded", "saleday" }, Loc.GetString("cmd-contractshift-hint-event")),
            2 => WGContractCommandHelpers.Contractors(),
            _ => CompletionResult.Empty,
        };
    }
}

/// <summary>Posts offers from a template with an admin's own title, briefing, pay and time: an event's one-off work.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class ContractCustomCommand : LocalizedEntityCommands
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private WGContractSystem _contracts = default!;

    public override string Command => "contractcustom";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is not (6 or 8) || !_proto.HasIndex<WGContractPrototype>(args[0]) || !int.TryParse(args[1], out var pay)
            || !int.TryParse(args[2], out var minutes) || !int.TryParse(args[3], out var copies) || pay < 0 || minutes < 0 || copies < 1)
        {
            shell.WriteError(Help);
            return;
        }

        WGContractHolder? reserved = null;
        if (args.Length == 8 && (reserved = await WGContractCommandHelpers.Find(shell, _players, _locator, _contracts, args[6], args[7])) == null)
            return;

        var posted = _contracts.PostCustom(args[0], new WGContractCustomOffer(args[4], args[5], pay, minutes, copies), reserved);
        if (posted.Count == 0)
        {
            shell.WriteError(Loc.GetString("cmd-contractpost-failed", ("template", args[0])));
            return;
        }

        shell.WriteLine(Loc.GetString("wg-contract-admin-posted", ("count", posted.Count), ("id", posted[0].Id),
            ("title", _contracts.Title(posted[0])), ("reward", posted[0].Reward)));
        _adminLog.Add(LogType.AdminCommands, LogImpact.Low,
            $"{shell.Player?.Name ?? "Server"} posted {posted.Count} of {args[0]} as #{posted[0].Id} \"{_contracts.Title(posted[0])}\" for {posted[0].Reward}");
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(CompletionHelper.PrototypeIDs<WGContractPrototype>(), Loc.GetString("cmd-contractpost-hint")),
            2 => CompletionResult.FromHint(Loc.GetString("cmd-contractcustom-hint-pay")),
            3 => CompletionResult.FromHint(Loc.GetString("cmd-contractcustom-hint-minutes")),
            4 => CompletionResult.FromHint(Loc.GetString("cmd-contractcustom-hint-copies")),
            5 => CompletionResult.FromHint(Loc.GetString("cmd-contractcustom-hint-title")),
            6 => CompletionResult.FromHint(Loc.GetString("cmd-contractcustom-hint-briefing")),
            7 => WGContractCommandHelpers.Players(_players, Loc.GetString("cmd-wg_contracts-hint-player")),
            8 => WGContractCommandHelpers.Characters(_players, _contracts, args[6], Loc.GetString("cmd-wg_contracts-hint-character")),
            _ => CompletionResult.Empty,
        };
    }
}
