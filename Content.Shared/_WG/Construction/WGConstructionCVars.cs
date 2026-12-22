using Robust.Shared.Configuration;

namespace Content.Shared._WG.Construction;

/// <summary>Settings for flatpacks and the construction menu.</summary>
[CVarDefs]
public sealed class WGConstructionCVars
{
    /// <summary>
    /// Share of its purchase price a bought flatpack resells for (#416). Zero gives bought flatpacks their normal price.
    /// </summary>
    public static readonly CVarDef<float> FlatpackResaleShare =
        CVarDef.Create("wg.flatpack.resale_share", 0.8f, CVar.SERVERONLY);

    /// <summary>The recipes the player marked as favorites in the construction menu, as IDs joined by commas.</summary>
    public static readonly CVarDef<string> Favorites =
        CVarDef.Create("wg.construction.favorites", "", CVar.CLIENTONLY | CVar.ARCHIVE);
}
