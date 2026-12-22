using Robust.Shared.Configuration;

namespace Content.Shared._WG.RoundEndNames;

/// <summary>Whether a player's account name is shown at round end.</summary>
[CVarDefs]
public sealed class WGRoundEndNameCVars
{
    /// <summary>
    /// Leaves the player's account name off the round end summary, for everyone but admins. Replicated, so the server
    /// reads each player's choice.
    /// </summary>
    public static readonly CVarDef<bool> HideName =
        CVarDef.Create("wg.round_end.hide_name", false, CVar.CLIENT | CVar.REPLICATED | CVar.ARCHIVE);
}
