using Robust.Shared.Configuration;

namespace Content.Shared._WG.Ghost;

/// <summary>Client cvars for the ghost orbit diagnostics.</summary>
[CVarDefs]
public sealed class GhostOrbitDiagnosticsCVars
{
    /// <summary>
    /// Logs, as warnings in the client log and console, every way the local ghost's orbit ends, with a stack trace.
    /// Off by default and not saved, so it lasts one session.
    /// </summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.ghost.orbit_diagnostics", false, CVar.CLIENTONLY);
}
