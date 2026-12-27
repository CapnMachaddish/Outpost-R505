using Robust.Shared.Configuration;

namespace Content.Shared._WG.AiCoreCell;

/// <summary>Power for AI cores.</summary>
[CVarDefs]
public sealed class AiCoreCellCVars
{
    /// <summary>Whether an AI core needs power, from its grid or its own cell. Off, every core always runs.</summary>
    public static readonly CVarDef<bool> NeedsPower =
        CVarDef.Create("wg.ai_core.needs_power", true, CVar.SERVERONLY);

    /// <summary>Joules a second a core takes from its own cell while its grid gives it none.</summary>
    public static readonly CVarDef<float> Drain =
        CVarDef.Create("wg.ai_core.drain", 0.6f, CVar.SERVERONLY);
}
