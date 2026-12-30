using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Server.Database;
using Content.Shared._WG.FactionLock;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.FactionLock;

/// <summary>Opens the staff panel for faction locks, on a player if one is named.</summary>
[AdminCommand(WGFactionLockPanel.Look)]
public sealed partial class WGFactionLockCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private WGFactionLockSystem _locks = default!;

    public override string Command => "factionlock";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } staff)
        {
            shell.WriteError(Loc.GetString("cmd-factionlock-server"));
            return;
        }
        if (args.Length > 1)
        {
            shell.WriteError(Help);
            return;
        }
        if (args.Length == 0)
            _locks.OpenPanel(staff);
        else if (Guid.TryParse(args[0], out var id))
            _locks.OpenPanel(staff, new NetUserId(id));
        else if (await WGFactionLockCommandHelpers.FindPlayer(_locator, shell, args[0]) is { } target)
            _locks.OpenPanel(staff, target.UserId, target.Username);
    }

    public override async ValueTask<CompletionResult> GetCompletionAsync(IConsoleShell shell, string[] args, string argStr, CancellationToken cancel) =>
        args.Length == 1 ? await _locks.CompletePlayer(args[0]) : CompletionResult.Empty;
}

/// <summary>Shows a player's per-character faction locks.</summary>
[AdminCommand(AdminFlags.Moderator)]
public sealed partial class WGFactionLockGetCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private WGFactionLockSystem _locks = default!;

    public override string Command => "factionlock_get";
    public override string Description => Loc.GetString("wg-faction-lock-cmd-get-desc");
    public override string Help => Loc.GetString("wg-faction-lock-cmd-get-help");

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 1 or > 2)
        {
            shell.WriteError(Help);
            return;
        }
        var slot = 0;
        if (args.Length == 2 && !WGFactionLockCommandHelpers.TryParseSlot(shell, args[1], out slot))
            return;
        if (await WGFactionLockCommandHelpers.FindPlayer(_locator, shell, args[0]) is not { } target)
            return;
        var entries = await _db.GetCharacterFactionLocksAsync(target.UserId.UserId);
        if (args.Length == 2)
        {
            entries = entries.Where(e => e.Slot == slot).ToList();
            if (entries.Count == 0)
            {
                shell.WriteError(Loc.GetString("wg-faction-lock-cmd-slot-not-found", ("slot", slot)));
                return;
            }
        }
        if (entries.Count == 0)
            shell.WriteLine(Loc.GetString("wg-faction-lock-cmd-none", ("player", target.Username)));
        foreach (var entry in entries)
        {
            shell.WriteLine(entry.Faction == null
                ? Loc.GetString("wg-faction-lock-cmd-unlocked", ("slot", entry.Slot), ("name", entry.CharacterName))
                : Loc.GetString("wg-faction-lock-cmd-entry", ("slot", entry.Slot), ("name", entry.CharacterName),
                    ("faction", WGFactionLockCommandHelpers.Describe(entry.Faction, _prototypes))));
        }
    }

    public override ValueTask<CompletionResult> GetCompletionAsync(IConsoleShell shell, string[] args, string argStr, CancellationToken cancel) =>
        WGFactionLockCommandHelpers.Complete(_locks, args, 2);
}

/// <summary>Clears a character's faction lock so they can join another faction.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class WGFactionLockResetCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private WGFactionLockSystem _locks = default!;

    public override string Command => "factionlock_reset";
    public override string Description => Loc.GetString("wg-faction-lock-cmd-reset-desc");
    public override string Help => Loc.GetString("wg-faction-lock-cmd-reset-help");

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 2)
        {
            shell.WriteError(Help);
            return;
        }
        if (!WGFactionLockCommandHelpers.TryParseSlot(shell, args[1], out var slot) ||
            await WGFactionLockCommandHelpers.ChangeLock(shell, _locator, _locks, args[0], slot, null) is not ({ } target, { } entry))
            return;
        shell.WriteLine(Loc.GetString("wg-faction-lock-cmd-cleared", ("player", target.Username), ("slot", slot), ("name", entry.CharacterName)));
    }

    public override ValueTask<CompletionResult> GetCompletionAsync(IConsoleShell shell, string[] args, string argStr, CancellationToken cancel) =>
        WGFactionLockCommandHelpers.Complete(_locks, args, 2);
}

/// <summary>Sets a character's faction lock to a non-civilian faction id.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class WGFactionLockSetCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private WGFactionLockSystem _locks = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public override string Command => "factionlock_set";
    public override string Description => Loc.GetString("wg-faction-lock-cmd-set-desc");
    public override string Help => Loc.GetString("wg-faction-lock-cmd-set-help");

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 3)
        {
            shell.WriteError(Help);
            return;
        }
        if (!WGFactionLockCommandHelpers.TryParseSlot(shell, args[1], out var slot))
            return;
        var faction = WGFactionLockPolicy.LockedFactionOf(args[2]);
        if (faction == null || !_locks.IsLockableFaction(faction))
        {
            shell.WriteError(Loc.GetString("wg-faction-lock-cmd-invalid-faction", ("faction", args[2])));
            return;
        }
        if (await WGFactionLockCommandHelpers.ChangeLock(shell, _locator, _locks, args[0], slot, faction) is not ({ } target, { } entry))
            return;
        shell.WriteLine(Loc.GetString("wg-faction-lock-cmd-set", ("player", target.Username), ("slot", slot),
            ("name", entry.CharacterName), ("faction", WGFactionLockCommandHelpers.Describe(faction, _prototypes))));
    }

    public override ValueTask<CompletionResult> GetCompletionAsync(IConsoleShell shell, string[] args, string argStr, CancellationToken cancel) =>
        WGFactionLockCommandHelpers.Complete(_locks, args, 3);
}

/// <summary>Argument parsing and lock changes shared by the factionlock commands.</summary>
internal static class WGFactionLockCommandHelpers
{
    /// <summary>Parses a non-negative slot, writing an error when it isn't one.</summary>
    public static bool TryParseSlot(IConsoleShell shell, string arg, out int slot)
    {
        if (int.TryParse(arg, out slot) && slot >= 0)
            return true;
        shell.WriteError(Loc.GetString("wg-faction-lock-cmd-invalid-slot", ("slot", arg)));
        return false;
    }

    /// <summary>Finds a player by name or id, writing an error when there is none.</summary>
    public static async Task<LocatedPlayerData?> FindPlayer(IPlayerLocator locator, IConsoleShell shell, string name)
    {
        var target = await locator.LookupIdByNameOrIdAsync(name);
        if (target == null)
            shell.WriteError(Loc.GetString("wg-faction-lock-cmd-player-not-found", ("player", name)));
        return target;
    }

    /// <summary>Sets or clears a slot's lock and logs it; null, after writing the error, when the player or slot isn't found.</summary>
    public static async Task<(LocatedPlayerData Target, WGStoredCharacterFaction Entry)?> ChangeLock(IConsoleShell shell,
        IPlayerLocator locator, WGFactionLockSystem locks, string name, int slot, string? faction)
    {
        if (await FindPlayer(locator, shell, name) is not { } target)
            return null;
        var (outcome, entry) = await locks.ChangeLockAsync(shell.Player, target.UserId, target.Username, slot, faction);
        if (outcome is WGFactionLockOutcome.Done or WGFactionLockOutcome.Same && entry != null)
            return (target, entry);
        shell.WriteError(outcome == WGFactionLockOutcome.NoCharacter
            ? Loc.GetString("wg-faction-lock-cmd-slot-not-found", ("slot", slot))
            : Loc.GetString($"wg-faction-lock-panel-result-{outcome.ToString().ToLowerInvariant()}"));
        return null;
    }

    /// <summary>Completes a player, then their slot, then a faction, up to <paramref name="count"/> arguments.</summary>
    public static async ValueTask<CompletionResult> Complete(WGFactionLockSystem locks, string[] args, int count)
    {
        if (args.Length > count)
            return CompletionResult.Empty;
        return args.Length switch
        {
            1 => await locks.CompletePlayer(args[0]),
            2 => await locks.CompleteSlot(args[0]),
            3 => locks.CompleteFaction(),
            _ => CompletionResult.Empty,
        };
    }

    /// <summary>A faction's display name followed by its id.</summary>
    public static string Describe(string faction, IPrototypeManager prototypes) =>
        $"{WGFactionLockPolicy.DisplayName(faction, prototypes)} ({faction})";
}
