namespace Content.Server._WG.PlanetSignals;

/// <summary>Something given away on its world's signal list by name and position, such as a warrant target a repaired comms mast found.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGPlanetSignalRevealedComponent : Component
{
    /// <summary>What the list calls it, already localized.</summary>
    [ViewVariables]
    public string Name = string.Empty;
}
