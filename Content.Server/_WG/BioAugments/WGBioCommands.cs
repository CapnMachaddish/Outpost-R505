using System.Linq;
using Content.Server._WG.Augments;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared._WG.BioAugments;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.BioAugments;

/// <summary>Validate the target, stage or dose count and optional persistence flag for bioaugment commands.</summary>
public abstract partial class WGBioCommand : LocalizedEntityCommands
{
    [Dependency] private WGAugmentSystem _augments = default!;
    [Dependency] private WGBioAugmentSystem _bio = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IAdminLogManager _log = default!;

    internal const string Add = "wg_bioaugments_add";
    internal const string All = "wg_bioaugments_all";
    internal const string Remove = "wg_bioaugments_remove";
    internal const string Clear = "wg_bioaugments_clear";
    internal const string Serum = "wg_bioaugments_serum";
    internal const string Bank = "wg_bioaugments_bank";
    internal const string Status = "wg_bioaugments_status";
    private const string Persist = "--persist";

    private int UnitLimit => Command == Bank ? WGBioOrder.BankCapacity : WGBioReserve.MaxDoses;

    private int Required => Command switch
    {
        Add => 3,
        Clear or Status => 1,
        _ => 2,
    };

    private bool OptionalSave => Command is not (Status or Bank or Serum);

    /// <summary>A completed selection must still refer to the same account and deployed body.</summary>
    internal static IEnumerable<(string Selector, string Account, EntityUid Body)> Selectors(
        IEnumerable<(string Name, string Account, EntityUid Body)> characters)
    {
        foreach (var (name, account, body) in characters)
            yield return ($"{name} ({account} #{body})", account, body);
    }

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var persist = OptionalSave && args.Length == Required + 1 && args[^1] == Persist;
        if (args.Length != Required && !persist)
        {
            shell.WriteError(Help);
            return;
        }

        // Recheck the roster in case someone entered cryo or disconnected after completion.
        var matches = Selectors(_augments.DeployedBioCharacters())
            .Where(c => c.Selector.Equals(args[0], StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        if (matches.Length != 1)
        {
            shell.WriteError(Loc.GetString("wg-bio-admin-target"));
            return;
        }

        var uid = matches[0].Body;
        if (Command == Status)
        {
            shell.WriteLine(_bio.AdminStatus(uid));
            return;
        }

        var mutation = "";
        if (Command is Add or Remove)
        {
            mutation = args[1];
            if (!_proto.HasIndex<WGBioAugmentPrototype>(mutation))
            {
                shell.WriteError(Loc.GetString("wg-bio-admin-unknown", ("id", mutation)));
                return;
            }
        }

        var value = 0;
        if (Command is Add or All && (!int.TryParse(args[Required - 1], out value) || value is < 1 or > 3))
        {
            shell.WriteError(Loc.GetString("wg-bio-admin-stage"));
            return;
        }

        if (Command is Serum or Bank && (!int.TryParse(args[1], out value) || value < 0 || value > UnitLimit))
        {
            shell.WriteError(Loc.GetString("wg-bio-admin-units", ("cap", UnitLimit)));
            return;
        }

        if (_bio.AdminEdit(uid, new WGBioEdit(Command, mutation, value), persist) is { } error)
        {
            shell.WriteError(Loc.GetString(error));
            return;
        }

        _log.Add(LogType.AdminCommands, LogImpact.Medium,
            $"{shell.Player?.Name ?? "Server"} used {Command} {argStr} on {EntityManager.ToPrettyString(uid)}");
        shell.WriteLine(Loc.GetString(persist || Command == Bank ? "wg-bio-admin-saved" : "wg-bio-admin-applied"));
        shell.WriteLine(_bio.AdminStatus(uid));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length == 1)
        {
            var characters = Selectors(_augments.DeployedBioCharacters())
                .OrderBy(c => c.Selector, StringComparer.OrdinalIgnoreCase)
                .Select(c => new CompletionOption(c.Selector, c.Account));
            return CompletionResult.FromHintOptions(characters, Loc.GetString("wg-bio-admin-character"));
        }
        if (args.Length == 2 && Command is Add or Remove)
        {
            return CompletionResult.FromHintOptions(_proto.EnumeratePrototypes<WGBioAugmentPrototype>()
                .OrderBy(p => p.ID).Select(p => new CompletionOption(p.ID, Loc.GetString(p.Name))),
                Loc.GetString("wg-bio-admin-id"));
        }
        if (args.Length == Required && Command is Add or All)
            return CompletionResult.FromHintOptions(new[] { "1", "2", "3" }, Loc.GetString("wg-bio-admin-stage"));
        if (args.Length == 2 && Command is Serum or Bank)
            return CompletionResult.FromHint(Loc.GetString("wg-bio-admin-units", ("cap", UnitLimit)));
        if (args.Length == Required + 1 && OptionalSave)
            return CompletionResult.FromHintOptions(new[] { Persist }, Loc.GetString("wg-bio-admin-save-hint"));

        return CompletionResult.Empty;
    }
}

/// <summary>Grant a mutation or set its stage.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed class WGBioAddCommand : WGBioCommand
{
    public override string Command => Add;
}

/// <summary>Set every mutation to the specified stage.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed class WGBioAllCommand : WGBioCommand
{
    public override string Command => All;
}

/// <summary>Remove one mutation without a refund.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed class WGBioRemoveCommand : WGBioCommand
{
    public override string Command => Remove;
}

/// <summary>Remove all mutations and the internal reserve without a refund.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed class WGBioClearCommand : WGBioCommand
{
    public override string Command => Clear;
}

/// <summary>Set the live serum reserve to 0–150 whole units.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed class WGBioSerumCommand : WGBioCommand
{
    public override string Command => Serum;
}

/// <summary>Set the saved black goo bank to 0–1000 whole units. Always persistent.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed class WGBioBankCommand : WGBioCommand
{
    public override string Command => Bank;
}

/// <summary>Show mutation stages, live serum, upkeep, rejection and banked goo.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed class WGBioStatusCommand : WGBioCommand
{
    public override string Command => Status;
}
