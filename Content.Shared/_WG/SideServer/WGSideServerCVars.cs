using Content.Shared._WG.Dials;
using Robust.Shared.Configuration;

namespace Content.Shared._WG.SideServer;

/// <summary>Settings for two game servers that share one database.</summary>
[CVarDefs]
public sealed class WGSideServerCVars
{
    /// <summary>
    /// What this server is to the others on its database: "off" (it has the database to itself), "main" or "side". Read
    /// once, when the server starts. Every server on the database needs a role and its own adminlogs.server_name.
    /// </summary>
    public static readonly CVarDef<string> Role =
        CVarDef.Create("wg.side.role", "off", CVar.SERVERONLY);

    /// <summary>
    /// Which money a side server uses: "shared" (the character's bank), "separate" (a wallet of this server's own) or
    /// "none" (everything is free and nothing pays). Anything else counts as "none". Read when a lobby opens and kept for
    /// the round. A change moves no money.
    /// </summary>
    public static readonly CVarDef<string> Money =
        CVarDef.Create("wg.side.money", "shared", CVar.SERVERONLY);

    /// <summary>What a character has in a side server's own wallet the first time it is used there.</summary>
    [WGDial("side-server", Min = 0, Max = 1000000000, Effect = WGDialAttribute.Restart)]
    public static readonly CVarDef<int> WalletStart =
        CVarDef.Create("wg.side.wallet_start", 75000, CVar.SERVERONLY);

    /// <summary>Seconds after which a server that no longer answers loses the accounts it holds.</summary>
    public static readonly CVarDef<int> Lapse =
        CVarDef.Create("wg.side.lapse_seconds", 60, CVar.SERVERONLY);
}
