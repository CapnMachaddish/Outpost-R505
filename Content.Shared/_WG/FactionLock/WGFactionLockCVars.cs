using Robust.Shared.Configuration;

namespace Content.Shared._WG.FactionLock;

/// <summary>Tuning for the FactionLock module.</summary>
[CVarDefs]
public sealed class WGFactionLockCVars
{
    /// <summary>Whether spawning into a non-civilian faction job locks the character; existing locks are enforced either way.</summary>
    public static readonly CVarDef<bool> Record =
        CVarDef.Create("wg.faction_lock.record", true, CVar.SERVERONLY);
}
