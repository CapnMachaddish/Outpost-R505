using Robust.Shared.Configuration;

namespace Content.Shared._WG.BoardingTube;

[CVarDefs]
public sealed partial class WGBoardingTubeCVars
{
    /// <summary>Whether boarding tubes can latch on to other ships. Off, those already in place let go.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.boarding_tube.enabled", true, CVar.SERVERONLY | CVar.ARCHIVE);
}
