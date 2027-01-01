namespace Content.Server._WG.NpcCrew.Components;

/// <summary>Limits a ship's crew to fighting NPC ships of these factions, never one with a player aboard.</summary>
[RegisterComponent]
public sealed partial class WGCrewFoesComponent : Component
{
    [ViewVariables]
    public HashSet<string> Factions = new();
}
