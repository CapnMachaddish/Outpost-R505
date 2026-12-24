using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceOni.HoldOn;

/// <summary>Someone who can take hold of a ship so firmly that others hang on to them through a crash.</summary>
[RegisterComponent]
public sealed partial class WGOniAnchorComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionOniHoldOn";

    [DataField]
    public EntityUid? ActionEntity;

    /// <summary>How long it takes to get a grip on the deck.</summary>
    [DataField]
    public TimeSpan SetTime = TimeSpan.FromSeconds(1);

    /// <summary>How many others can hang on.</summary>
    [DataField]
    public int Places = 3;

    /// <summary>How near they have to be, in tiles.</summary>
    [DataField]
    public float Reach = 1.5f;

    /// <summary>Stamina one jolt costs for each person kept in place, the Oni counted.</summary>
    [DataField]
    public float JoltStamina = 15f;

    /// <summary>How long one payment lasts in a crash, which can come as several knocks.</summary>
    [DataField]
    public TimeSpan CrashTime = TimeSpan.FromSeconds(1);

    /// <summary>How long one payment lasts against rushing air.</summary>
    [DataField]
    public TimeSpan WindTime = TimeSpan.FromSeconds(5);

    [DataField]
    public ProtoId<AlertPrototype> HoldAlert = "WGOniHoldingFast";

    [DataField]
    public ProtoId<AlertPrototype> ClingAlert = "WGOniClinging";

    [DataField]
    public SoundSpecifier SetSound = new SoundPathSpecifier("/Audio/Effects/metal_thud1.ogg", AudioParams.Default.WithVolume(2f));

    [DataField]
    public SoundSpecifier JoltSound = new SoundPathSpecifier("/Audio/Effects/metal_thud3.ogg", AudioParams.Default.WithVolume(3f));
}

/// <summary>Take hold of the deck, or let go of it.</summary>
public sealed partial class WGOniHoldOnActionEvent : InstantActionEvent;

/// <summary>An Oni got a grip on the deck, or was stopped.</summary>
[Serializable, NetSerializable]
public sealed partial class WGOniHoldOnDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Let go, from the alert that says you are holding on.</summary>
public sealed partial class WGOniLetGoAlertEvent : BaseAlertEvent;
