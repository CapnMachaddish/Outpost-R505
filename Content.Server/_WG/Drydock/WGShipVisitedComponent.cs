namespace Content.Server._WG.Drydock;

/// <summary>When a player was last aboard a grid, for whoever is about to break it up.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGShipVisitedComponent : Component
{
    /// <summary>Game time at which a player was last seen aboard.</summary>
    [ViewVariables]
    public TimeSpan LastAboard;
}
