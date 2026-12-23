using Robust.Shared.Configuration;

namespace Content.Shared._WG.PowderToy;

/// <summary>Server settings for The Powder Toy's shared gallery.</summary>
[CVarDefs]
public sealed class PowderGalleryCVars
{
    /// <summary>Whether players can browse and share creations.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.powdertoy.gallery", true, CVar.SERVERONLY);

    /// <summary>Most creations one player may share in a day. 0 for no limit.</summary>
    public static readonly CVarDef<int> DailyShares =
        CVarDef.Create("wg.powdertoy.daily_shares", 10, CVar.SERVERONLY);

    /// <summary>Most creations one player may have in the gallery. 0 for no limit.</summary>
    public static readonly CVarDef<int> MaxCreations =
        CVarDef.Create("wg.powdertoy.max_creations", 50, CVar.SERVERONLY);

    /// <summary>Creations one player may open per minute.</summary>
    public static readonly CVarDef<int> OpensPerMinute =
        CVarDef.Create("wg.powdertoy.opens_per_minute", 20, CVar.SERVERONLY);
}
