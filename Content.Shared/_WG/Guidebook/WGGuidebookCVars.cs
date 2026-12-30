using Robust.Shared.Configuration;

namespace Content.Shared._WG.Guidebook;

/// <summary>Settings for the guidebook.</summary>
[CVarDefs]
public sealed class WGGuidebookCVars
{
    /// <summary>Opens the stock guidebook window instead of the Wolfgate one. Read when the lobby or a round starts.</summary>
    public static readonly CVarDef<bool> Classic =
        CVarDef.Create("wg.guidebook.classic", false, CVar.CLIENTONLY | CVar.ARCHIVE);
}
