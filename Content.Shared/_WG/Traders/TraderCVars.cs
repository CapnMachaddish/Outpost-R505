using Robust.Shared.Configuration;

namespace Content.Shared._WG.Traders;

/// <summary>Server settings for what traders clear off their counters.</summary>
[CVarDefs]
public sealed class TraderCVars
{
    /// <summary>
    /// Seconds a receipt, or an NPC's ID card or PDA, lies by a trader before he throws it away. Zero turns it off.
    /// </summary>
    public static readonly CVarDef<float> LitterTime =
        CVarDef.Create("wg.traders.litter_time", 120f, CVar.SERVERONLY);

    /// <summary>
    /// Seconds an NPC's ID card lies away from any trader, with no player in sight, before it is removed. Zero turns it
    /// off.
    /// </summary>
    public static readonly CVarDef<float> NpcCardTime =
        CVarDef.Create("wg.traders.npc_card_time", 600f, CVar.SERVERONLY);
}
