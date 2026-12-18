using Robust.Shared.Prototypes;

namespace Content.Server._WG.NpcCrew.Components;

/// <summary>A deckhand's kit: the SRD it is given at spawn, in its bag or on its belt, else in hand.</summary>
[RegisterComponent]
public sealed partial class WGCrewRepairComponent : Component
{
    /// <summary>The SRD spawned on it. Null gives none.</summary>
    [DataField]
    public EntProtoId? Srd;
}
