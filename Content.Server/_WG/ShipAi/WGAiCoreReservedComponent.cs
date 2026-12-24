namespace Content.Server._WG.ShipAi;

/// <summary>The brain waiting in a core that a crew keeps for the AI it is looking for, so ghosts aren't offered it.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGAiCoreReservedComponent : Component;
