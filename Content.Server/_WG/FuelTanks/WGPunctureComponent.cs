namespace Content.Server._WG.FuelTanks;

/// <summary>
/// Remembers whether the last hit on a tank could set it off, for <see cref="WGPunctureTrigger"/>.
/// </summary>
[RegisterComponent, Access(typeof(WGPunctureSystem))]
public sealed partial class WGPunctureComponent : Component
{
    /// <summary>
    /// Whether the last hit pierced and came from a shot, a throw or a blast instead of a melee swing.
    /// </summary>
    [ViewVariables]
    public bool Punctured;
}
