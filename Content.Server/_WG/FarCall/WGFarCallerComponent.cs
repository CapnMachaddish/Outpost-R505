using Content.Shared._WG.FarCall;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.FarCall;

/// <summary>A body that can make one kind of loud call, and answer it from others that have the same one.</summary>
[RegisterComponent, Access(typeof(WGFarCallSystem))]
public sealed partial class WGFarCallerComponent : Component
{
    [DataField(required: true)]
    public ProtoId<WGFarCallPrototype> Call;

    [ViewVariables]
    public EntityUid? ActionEntity;
}
