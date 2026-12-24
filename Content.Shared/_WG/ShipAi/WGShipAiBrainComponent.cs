namespace Content.Shared._WG.ShipAi;

/// <summary>
/// An AI that started in its ship's core through Crew Setup. It has no ghost role, so its core stays empty for the rest of
/// the round once its player ghosts.
/// </summary>
[RegisterComponent]
public sealed partial class WGShipAiBrainComponent : Component;
