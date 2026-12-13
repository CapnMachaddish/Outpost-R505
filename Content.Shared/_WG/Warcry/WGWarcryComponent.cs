using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Warcry;

/// <summary>A body that can raise its faction's warcry. Holds the action that does it.</summary>
[RegisterComponent]
public sealed partial class WGWarcryComponent : Component
{
    [DataField(required: true)]
    public ProtoId<WGWarcryPrototype> Warcry;

    [ViewVariables]
    public EntityUid? ActionEntity;
}

/// <summary>A body that answered a warcry: it endures until <see cref="Until"/> and rests until <see cref="RestUntil"/>.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGRalliedComponent : Component
{
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan RestUntil;

    /// <summary>What stamina damage is multiplied by while enduring.</summary>
    [DataField, AutoNetworkedField]
    public float StaminaCoefficient = 1f;

    /// <summary>Whether the body has been told its endurance ran out.</summary>
    [ViewVariables]
    public bool Faded;
}

public sealed partial class WGWarcryActionEvent : InstantActionEvent;
