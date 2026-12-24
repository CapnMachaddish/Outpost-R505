namespace Content.Shared._WG.RaceOni.ShoulderLoad;

/// <summary>Raised on something a portal is about to send off, while it still stands where it was.</summary>
[ByRefEvent]
public readonly record struct WGLeavingThroughPortalEvent;
