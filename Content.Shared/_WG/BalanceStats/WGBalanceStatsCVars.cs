using Robust.Shared.Configuration;

namespace Content.Shared._WG.BalanceStats;

[CVarDefs]
public sealed class WGBalanceStatsCVars
{
    /// <summary>Whether fights are counted by weapon and written to the database. Turning it off drops what this round has so far.</summary>
    public static readonly CVarDef<bool> Stats =
        CVarDef.Create("wg.balance.stats", true, CVar.SERVERONLY);

    /// <summary>Days a round's fight statistics are kept; 0 keeps them for good.</summary>
    public static readonly CVarDef<int> StatsDays =
        CVarDef.Create("wg.balance.stats_days", 90, CVar.SERVERONLY);
}
