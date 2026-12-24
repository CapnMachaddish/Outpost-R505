using Robust.Shared.Configuration;

namespace Content.Shared._WG.RaceHarpy;

/// <summary>Settings for what Harpies can do.</summary>
[CVarDefs]
public sealed class WGHarpyCVars
{
    /// <summary>IDs of <c>wgMimicSound</c> prototypes nobody can learn or make, with commas between them.</summary>
    public static readonly CVarDef<string> BlockedSounds =
        CVarDef.Create("wg.harpy.blocked_sounds", string.Empty, CVar.SERVERONLY);
}