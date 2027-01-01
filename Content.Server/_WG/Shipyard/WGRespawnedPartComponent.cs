namespace Content.Server._WG.Shipyard;

/// <summary>
/// A part its owner spawns itself and keeps no saved link to, such as a reactor's or turbine's pipe. A resale copy
/// leaves it behind, or the owner would spawn a second one on top of it.
/// </summary>
[RegisterComponent]
public sealed partial class WGRespawnedPartComponent : Component;
