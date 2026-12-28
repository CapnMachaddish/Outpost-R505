using Robust.Shared.Configuration;

namespace Content.Shared._WG.AiCockpit;

/// <summary>One switch for each new help an AI has at hand, so that one can be turned off in a live round.</summary>
[CVarDefs]
public sealed class AiCockpitCVars
{
    /// <summary>A click an AI is refused says why above the thing.</summary>
    public static readonly CVarDef<bool> Answers =
        CVarDef.Create("wg.ai.answers", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>An AI can search its ship by name and send its view there.</summary>
    public static readonly CVarDef<bool> Find =
        CVarDef.Create("wg.ai.find", true, CVar.SERVERONLY);

    /// <summary>At the helm, a held key gives an AI's movement keys back to its view.</summary>
    public static readonly CVarDef<bool> FreeEye =
        CVarDef.Create("wg.ai.free_eye", true, CVar.SERVER | CVar.REPLICATED);
}
