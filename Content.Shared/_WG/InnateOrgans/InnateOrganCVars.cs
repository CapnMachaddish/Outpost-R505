using Robust.Shared.Configuration;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>Limits on the organs a character may pick. Replicated so the studio checks what the server will.</summary>
[CVarDefs]
public sealed class InnateOrganCVars
{
    /// <summary>Points a character has for organs.</summary>
    public static readonly CVarDef<int> Budget =
        CVarDef.Create("wg.innate_organs.budget", 6, CVar.SERVER | CVar.REPLICATED);

    /// <summary>The most points drawbacks give back.</summary>
    public static readonly CVarDef<int> MaxRefund =
        CVarDef.Create("wg.innate_organs.max_refund", 4, CVar.SERVER | CVar.REPLICATED);

    /// <summary>The most organs with an action.</summary>
    public static readonly CVarDef<int> MaxActive =
        CVarDef.Create("wg.innate_organs.max_active", 2, CVar.SERVER | CVar.REPLICATED);

    /// <summary>The most organs for private interactions, which cost no points.</summary>
    public static readonly CVarDef<int> MaxAdult =
        CVarDef.Create("wg.intimacy_max_organs", 3, CVar.SERVER | CVar.REPLICATED);
}
