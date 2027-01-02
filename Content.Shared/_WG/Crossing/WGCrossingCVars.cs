using Robust.Shared.Configuration;

namespace Content.Shared._WG.Crossing;

/// <summary>Settings for walking from one server to the other.</summary>
[CVarDefs]
public sealed class WGCrossingCVars
{
    /// <summary>
    /// Whether people can leave this server for the other one. Whoever is on their way to this one is taken in either way, or what
    /// they carry would wait for ever.
    /// </summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.crossing.enabled", false, CVar.SERVERONLY);

    /// <summary>Where players reach this server, such as ss14://example.com:1212. Without it nobody is sent here.</summary>
    public static readonly CVarDef<string> Address =
        CVarDef.Create("wg.crossing.address", "", CVar.SERVERONLY);
}
