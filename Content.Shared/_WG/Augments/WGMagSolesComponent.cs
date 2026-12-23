using Content.Shared.Actions;
using Content.Shared.Alert;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Augments;

/// <summary>
/// On a body with magnetic soles in its feet: magboots their owner switches on and off with an action, with the same
/// slowdown. Kept for as long as one working foot has <see cref="WGMagSoleFootComponent"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, Access(typeof(WGMagSolesSystem))]
public sealed partial class WGMagSolesComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Enabled;

    [DataField]
    public float WalkModifier = 0.9f;

    [DataField]
    public float SprintModifier = 0.85f;

    [DataField]
    public EntProtoId Action = "WGActionToggleMagSoles";

    [ViewVariables]
    public EntityUid? ActionEntity;

    [DataField]
    public ProtoId<AlertPrototype> Alert = "Magboots";
}

/// <summary>Magnets in the sole of a foot, which give its body <see cref="WGMagSolesComponent"/>.</summary>
[RegisterComponent]
public sealed partial class WGMagSoleFootComponent : Component
{
    /// <summary>The body this foot gives the soles to, while it is attached and working.</summary>
    [ViewVariables]
    public EntityUid? Body;
}

public sealed partial class WGToggleMagSolesEvent : InstantActionEvent;
