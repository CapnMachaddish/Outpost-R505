using Robust.Shared.Configuration;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Ghost;

/// <summary>What a player hears as a ghost.</summary>
[CVarDefs]
public sealed class WGGhostHearingCVars
{
    /// <summary>
    /// A ghost hears all speech and radio, not only what is near it. The ghost's hearing action saves the last choice
    /// here. Replicated, so the server applies it to each new ghost.
    /// </summary>
    public static readonly CVarDef<bool> HearAll =
        CVarDef.Create("wg.ghost.hear_all", true, CVar.CLIENT | CVar.ARCHIVE | CVar.REPLICATED);
}

/// <summary>Tells a player's client to save the hearing they just picked with the ghost's action.</summary>
[Serializable, NetSerializable]
public sealed class WGGhostHearingChosenEvent(bool hearAll) : EntityEventArgs
{
    public readonly bool HearAll = hearAll;
}
