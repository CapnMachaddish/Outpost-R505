using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Allergies;

/// <summary>Reagents a character digests safely where the rest of their species doesn't.</summary>
[RegisterComponent]
public sealed partial class WGReagentToleranceComponent : Component
{
    [DataField(required: true)]
    public HashSet<ProtoId<ReagentPrototype>> Reagents = new();
}
