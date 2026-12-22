using Robust.Shared.Configuration;

namespace Content.Shared._WG.BankLedger;

/// <summary>Settings for the per-round economy dump and the staff money alerts (#1347).</summary>
[CVarDefs]
public sealed class WGEconomyCVars
{
    /// <summary>Whether each round's bank and company transactions are written to /wg_economy in the server data folder.</summary>
    public static readonly CVarDef<bool> DumpEnabled =
        CVarDef.Create("wg.economy.dump_enabled", false, CVar.SERVERONLY);

    /// <summary>
    /// Whether the dump holds usernames, account ids, character names and notes, which can name people. Off, each player has a
    /// random id that lasts one round. Company names are kept either way.
    /// </summary>
    public static readonly CVarDef<bool> DumpNames =
        CVarDef.Create("wg.economy.dump_names", false, CVar.SERVERONLY);

    /// <summary>How many rounds of economy dumps to keep; older round folders are deleted at startup. 0 keeps all.</summary>
    public static readonly CVarDef<int> DumpRounds =
        CVarDef.Create("wg.economy.dump_rounds", 200, CVar.SERVERONLY);

    /// <summary>Credits one character may receive within the alert window before staff are alerted. 0 turns alerts off.</summary>
    public static readonly CVarDef<int> AlertAmount =
        CVarDef.Create("wg.economy.alert_amount", 500_000, CVar.SERVERONLY);

    /// <summary>The window, in minutes, that the alert amount is counted over.</summary>
    public static readonly CVarDef<int> AlertMinutes =
        CVarDef.Create("wg.economy.alert_minutes", 10, CVar.SERVERONLY);
}
