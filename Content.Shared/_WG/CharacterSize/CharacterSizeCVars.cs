using Robust.Shared.Configuration;

namespace Content.Shared._WG.CharacterSize;

/// <summary>Independent settings for the physical consequences of size.</summary>
[CVarDefs]
public sealed class CharacterSizeCVars
{
    /// <summary>Momentum, exertion, footfalls and action delays.</summary>
    public static readonly CVarDef<bool> Movement = CVarDef.Create("wg.size.movement", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Vents, chairs, beds and locker space.</summary>
    public static readonly CVarDef<bool> Clearance = CVarDef.Create("wg.size.clearance", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Relative pulling speed and assistance lifting a patient.</summary>
    public static readonly CVarDef<bool> Handling = CVarDef.Create("wg.size.handling", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Stamina per second at double effort. Zero disables exertion costs.</summary>
    public static readonly CVarDef<float> Exertion = CVarDef.Create("wg.size.exertion", 2f, CVar.SERVERONLY);
}
