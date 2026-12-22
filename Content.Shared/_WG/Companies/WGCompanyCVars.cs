using Robust.Shared.Configuration;

namespace Content.Shared._WG.Companies;

/// <summary>Server settings for creating companies, and what a member shows of theirs.</summary>
[CVarDefs]
public sealed class WGCompanyCVars
{
    /// <summary>Hours a player must have played in total before they can create a company.</summary>
    public static readonly CVarDef<int> CreateHours =
        CVarDef.Create("wg.companies.create_hours", 25, CVar.SERVERONLY);

    /// <summary>
    /// The player's choice to show their company rank as their job title when they spawn as a member. Off keeps the title of
    /// the job, or their own; the company line on the ID stays.
    /// </summary>
    public static readonly CVarDef<bool> ShowRankTitle =
        CVarDef.Create("wg.companies.show_rank_title", true, CVar.CLIENT | CVar.REPLICATED | CVar.ARCHIVE);

    /// <summary>Thalers taken from the founder's bank to create a company; the fee leaves the economy.</summary>
    public static readonly CVarDef<int> CreateFee =
        CVarDef.Create("wg.companies.create_fee", 100_000, CVar.SERVERONLY);
}
