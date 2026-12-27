namespace Content.Server._WG.NpcCrew.Components;

/// <summary>Numob traits every crewman posted on this ship gets after his profile's, such as its ship doctrine.</summary>
[RegisterComponent]
public sealed partial class WGCrewShipTraitsComponent : Component
{
    [DataField]
    public List<string> Traits = new();
}
