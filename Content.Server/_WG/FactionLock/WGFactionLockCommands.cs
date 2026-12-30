using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Shared._WG.FactionLock;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.FactionLock;

/// <summary>Shows a player's per-character faction locks.</summary>
[AdminCommand(AdminFlags.Moderator)]
public sealed partial class WGFactionLockGetCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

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
}

/// <summary>Clears a character's faction lock so they can join another faction.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class WGFactionLockResetCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private WGFactionLockSystem _locks = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;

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
            await WGFactionLockCommandHelpers.ChangeLock(shell, _locator, _locks, _adminLog, args[0], slot, null) is not ({ } target, { } entry))
            return;
        shell.WriteLine(Loc.GetString("wg-faction-lock-cmd-cleared", ("player", target.Username), ("slot", slot), ("name", entry.CharacterName)));
    }
}

/// <summary>Sets a character's faction lock to a non-civilian faction id.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class WGFactionLockSetCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private WGFactionLockSystem _locks = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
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
        if (await WGFactionLockCommandHelpers.ChangeLock(shell, _locator, _locks, _adminLog, args[0], slot, faction) is not ({ } target, { } entry))
            return;
        shell.WriteLine(Loc.GetString("wg-faction-lock-cmd-set", ("player", target.Username), ("slot", slot),
            ("name", entry.CharacterName), ("faction", WGFactionLockCommandHelpers.Describe(faction, _prototypes))));
    }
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
        IPlayerLocator locator, WGFactionLockSystem locks, IAdminLogManager adminLog, string name, int slot, string? faction)
    {
        if (await FindPlayer(locator, shell, name) is not { } target)
            return null;
        if (await locks.SetLockAsync(target.UserId, slot, faction) is not { } entry)
        {
            shell.WriteError(Loc.GetString("wg-faction-lock-cmd-slot-not-found", ("slot", slot)));
            return null;
        }
        adminLog.Add(LogType.AdminCommands, LogImpact.Medium,
            $"{shell.Player?.Name ?? "Server"} set faction lock for {target.Username} slot {slot} ({entry.CharacterName}) to {faction ?? "none"}");
        return (target, entry);
    }

    /// <summary>A faction's display name followed by its id.</summary>
    public static string Describe(string faction, IPrototypeManager prototypes) =>
        $"{WGFactionLockPolicy.DisplayName(faction, prototypes)} ({faction})";
}
