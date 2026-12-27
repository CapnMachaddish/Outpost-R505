using Robust.Shared.Configuration;

namespace Content.Shared._WG.TidyMagnet;

/// <summary>
/// Switches and values for every tidy magnet on the server. A value at its default leaves each magnet to its own
/// setting; any other value is used in place of that setting, whatever the window or the map says.
/// </summary>
[CVarDefs]
public sealed class WGTidyMagnetCVars
{
    /// <summary>Whether station tidy magnets move anything. Off, they show as switched off.</summary>
    public static readonly CVarDef<bool> Station =
        CVarDef.Create("wg.tidy_magnet.station", true, CVar.SERVERONLY);

    /// <summary>Whether ship tidy magnets move anything. Off, they show as switched off.</summary>
    public static readonly CVarDef<bool> Hull =
        CVarDef.Create("wg.tidy_magnet.hull", true, CVar.SERVERONLY);

    /// <summary>Seconds an item lies untouched before it is taken, in place of Lying Time in the window. 0 leaves it to the window.</summary>
    public static readonly CVarDef<float> LyingTime =
        CVarDef.Create("wg.tidy_magnet.lying_time", 0f, CVar.SERVERONLY);

    /// <summary>Seconds between two pickups, in place of Wait Between Items in the window. 0 leaves it to the window.</summary>
    public static readonly CVarDef<float> Wait =
        CVarDef.Create("wg.tidy_magnet.wait", 0f, CVar.SERVERONLY);

    /// <summary>
    /// Seconds between two looks over the area, in place of the prototype's scanInterval. The window doesn't have it.
    /// 0 leaves it to the prototype.
    /// </summary>
    public static readonly CVarDef<float> ScanInterval =
        CVarDef.Create("wg.tidy_magnet.scan_interval", 0f, CVar.SERVERONLY);

    /// <summary>Items a pile holds, in place of Largest Pile in the window. 0 leaves it to the window.</summary>
    public static readonly CVarDef<int> PileLimit =
        CVarDef.Create("wg.tidy_magnet.pile_limit", 0, CVar.SERVERONLY);

    /// <summary>
    /// Whether real trash is destroyed, in place of Laser Trash in the window: 1 for yes, 0 for no, on ships as well.
    /// -1 leaves it to the window.
    /// </summary>
    public static readonly CVarDef<int> Laser =
        CVarDef.Create("wg.tidy_magnet.laser", -1, CVar.SERVERONLY);

    /// <summary>
    /// The most an item may be worth to be destroyed, in thalers, in place of maxPrice in every Laser rule. The window
    /// doesn't have it. -1 leaves it to the rules.
    /// </summary>
    public static readonly CVarDef<float> LaserMaxPrice =
        CVarDef.Create("wg.tidy_magnet.laser_max_price", -1f, CVar.SERVERONLY);

    /// <summary>
    /// Whether a full pile sends its least valuable item to a disposal unit, in place of Send Overflow to Disposal in the
    /// window: 1 for yes, 0 for no, on ships as well. -1 leaves it to the window.
    /// </summary>
    public static readonly CVarDef<int> Overflow =
        CVarDef.Create("wg.tidy_magnet.overflow", -1, CVar.SERVERONLY);
}
