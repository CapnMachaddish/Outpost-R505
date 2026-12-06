using Content.Shared.Actions;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Augments;

/// <summary>Eyes with a HUD that an action switches on and off. It starts on.</summary>
[RegisterComponent]
public sealed partial class WGHudEyesComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Action;

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>The HUD, put on the body while it is on.</summary>
    [DataField(required: true)]
    public ComponentRegistry Components = new();

    /// <summary>The parts of the HUD the eyes put on the body, which didn't already have them.</summary>
    [ViewVariables]
    public ComponentRegistry Added = new();

    [ViewVariables]
    public bool Enabled;

    [DataField]
    public SoundSpecifier? OnSound = new SoundPathSpecifier("/Audio/_White/Items/Goggles/activate.ogg");

    [DataField]
    public SoundSpecifier? OffSound = new SoundPathSpecifier("/Audio/_White/Items/Goggles/deactivate.ogg");
}

public sealed partial class WGToggleHudEyesEvent : InstantActionEvent;
