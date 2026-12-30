namespace Content.Server._WG.DockingTube;

/// <summary>Raised on a housing whose passage has a grip on another hull and has to let go of it now.</summary>
[ByRefEvent]
public readonly record struct WGDockingTubeCastOffEvent;
