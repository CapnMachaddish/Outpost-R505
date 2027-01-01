namespace Content.Server._WG.NpcCrew.Components;

/// <summary>
/// What a roster crewman wore when it came on post, slot by slot. Stripped (for surgery, by a looter, at death), it
/// goes and gets each piece back from where it was left, once it is up and has nothing more pressing.
/// </summary>
[RegisterComponent]
public sealed partial class WGCrewOutfitComponent : Component
{
    [ViewVariables]
    public Dictionary<string, EntityUid> Worn = new();
}
