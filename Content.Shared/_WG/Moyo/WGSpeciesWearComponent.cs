using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Moyo;

/// <summary>
/// Clothing cut for one body plan: only a humanoid of a listed species can put it on. WGSpeciesWearSystem turns everyone
/// else away at the equip attempt, on the client and the server alike.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGSpeciesWearComponent : Component
{
    /// <summary>The species that can wear this.</summary>
    [DataField(required: true)]
    public List<ProtoId<SpeciesPrototype>> Species = new();
}
