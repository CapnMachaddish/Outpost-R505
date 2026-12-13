namespace Content.Server._WG.Planets;

/// <summary>
/// On a mob prototype: planet wildlife spawned from it keeps its ghost role, which <see cref="WGPlanetFaunaSystem"/>
/// otherwise strips, so ghosts may take it where it roams.
/// </summary>
[RegisterComponent]
public sealed partial class WGPlanetWildlifeKeepsRoleComponent : Component;
