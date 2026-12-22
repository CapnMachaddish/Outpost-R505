using Robust.Shared.Configuration;

namespace Content.Shared._WG.CCVar;

/// <summary>Settings for the sound of someone gasping for air.</summary>
[CVarDefs]
public sealed class GaspCVars
{
    /// <summary>Which gasps this player hears, a <see cref="WGGaspSound"/>.</summary>
    public static readonly CVarDef<int> Sound =
        CVarDef.Create("wg.audio.gasps", (int) WGGaspSound.Realistic, CVar.CLIENTONLY | CVar.ARCHIVE);
}

/// <summary>The gasps a player can choose to hear.</summary>
public enum WGGaspSound : byte
{
    Realistic,
    Classic,
    None,
}
