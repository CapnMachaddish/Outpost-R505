using Content.Shared._Mono.Company;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PortableUplinks;

/// <summary>A store that only works on a grid with one of its company's requisition stations.</summary>
[RegisterComponent]
public sealed partial class WGPortableUplinkComponent : Component
{
    /// <summary>The company whose station has to be on the grid.</summary>
    [DataField(required: true)]
    public ProtoId<CompanyPrototype> Company;
}
