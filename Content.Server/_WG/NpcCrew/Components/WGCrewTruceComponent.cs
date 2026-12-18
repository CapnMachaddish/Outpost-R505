namespace Content.Server._WG.NpcCrew.Components;

/// <summary>A ship that is there for players: it takes no NPC crew's fire for an attack unless that crew was sent at it.</summary>
[RegisterComponent]
public sealed partial class WGCrewTruceComponent : Component;
