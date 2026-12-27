using Robust.Shared.Configuration;

namespace Content.Shared._WG.StartupPopups;

/// <summary>The one switch for windows that open by themselves on joining, in the lobby, at spawn or at round start.</summary>
[CVarDefs]
public sealed class WGStartupPopups
{
    /// <summary>Whether such windows open. The development and debug presets turn it off.</summary>
    public static readonly CVarDef<bool> Popups =
        CVarDef.Create("wg.startup.popups", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Whether a window may open by itself. Ask before marking it as seen.</summary>
    public static bool Allowed(IConfigurationManager cfg)
    {
        return cfg.GetCVar(Popups);
    }
}
