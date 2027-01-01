namespace Content.Server._WG.Encounters.Components;

/// <summary>
/// On an NPC hull: it offers no ghost roles. A ghost role set up there, such as a vessel AI core a ship repair
/// rebuilds, is taken off as it spawns (<c>WGNoGhostRolesSystem</c>); an emptied AI core isn't reopened and the
/// five-second check takes off any role left (<c>WGAiCoreGhostRoleSystem</c>).
/// </summary>
[RegisterComponent]
public sealed partial class WGNoGhostRolesComponent : Component;
