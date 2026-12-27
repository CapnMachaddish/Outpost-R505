using Robust.Shared.Configuration;

namespace Content.Shared._WG.Contracts;

/// <summary>Player settings for contracts.</summary>
[CVarDefs]
public sealed class WGContractCVars
{
    /// <summary>
    /// Whether the board offers this player the stories meant for new players. Off withdraws any chapter of them still
    /// waiting on the board; the player's place in them is kept. Replicated so the server can read it.
    /// </summary>
    public static readonly CVarDef<bool> NewcomerStories =
        CVarDef.Create("wg.contracts.newcomer_stories", true, CVar.ARCHIVE | CVar.CLIENT | CVar.REPLICATED);
}
