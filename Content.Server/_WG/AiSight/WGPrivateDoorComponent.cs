namespace Content.Server._WG.AiSight;

/// <summary>
/// A door its ship's owner marked private: the machines of the smaller room behind it aren't an AI's eyes. It is saved with
/// the ship.
/// </summary>
[RegisterComponent]
public sealed partial class WGPrivateDoorComponent : Component;
