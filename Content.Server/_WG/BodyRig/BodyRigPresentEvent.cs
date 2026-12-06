namespace Content.Server._WG.BodyRig;

/// <summary>Raised on a humanoid when its custom body was fitted to it or taken off, or a part of it was lost or put back.</summary>
[ByRefEvent]
public record struct BodyRigPresentEvent;
