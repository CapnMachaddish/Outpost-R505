using Content.Shared.Alert;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceArachnid.SpareLegs;

/// <summary>Can lift itself onto its back limbs once its walking legs fail. The action shows only then.</summary>
[RegisterComponent, Access(typeof(WGSpareLegsSystem))]
public sealed partial class WGSpareLegsComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionSpareLegs";

    [DataField]
    public EntityUid? ActionEntity;

    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGOnSpareLegs";

    [DataField]
    public TimeSpan RiseTime = TimeSpan.FromSeconds(5);
}
