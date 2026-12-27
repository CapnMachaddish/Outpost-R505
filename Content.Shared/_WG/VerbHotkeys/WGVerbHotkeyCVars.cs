using Robust.Shared.Configuration;

namespace Content.Shared._WG.VerbHotkeys;

/// <summary>The verbs the player has put on their verb hotkeys.</summary>
[CVarDefs]
public sealed class WGVerbHotkeyCVars
{
    /// <summary>A verb's name for each slot, one to a line; an empty line for a slot with none.</summary>
    public static readonly CVarDef<string> Verbs =
        CVarDef.Create("wg.verb_hotkeys", "", CVar.CLIENTONLY | CVar.ARCHIVE);
}
