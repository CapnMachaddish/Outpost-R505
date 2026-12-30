using Robust.Shared.Configuration;

namespace Content.Shared._WG.Billiards;

/// <summary>How the player controls a shot at a billiards table.</summary>
[CVarDefs]
public sealed class WGBilliardsCVars
{
    /// <summary>The mouse wheel sets the power and dragging only aims, instead of the wheel turning the aim.</summary>
    public static readonly CVarDef<bool> WheelPower =
        CVarDef.Create("wg.billiards.wheel_power", false, CVar.CLIENTONLY | CVar.ARCHIVE);
}
