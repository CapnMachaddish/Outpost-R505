using Content.Shared._WG.Tether;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceOni.Span;

/// <summary>Someone who can take hold of two ships at once and hand people across.</summary>
[RegisterComponent]
public sealed partial class WGOniSpannerComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionOniSpan";

    [DataField]
    public EntityUid? ActionEntity;

    /// <summary>The arms between the hulls, as the physics and the eye see them.</summary>
    [DataField]
    public ProtoId<RopeTypePrototype> Arms = "WGOniArms";

    /// <summary>Holds one end of the arms to a hull.</summary>
    [DataField]
    public EntProtoId Hold = "WGOniArmHold";

    /// <summary>The hand on the far hull, for people over there to click.</summary>
    [DataField]
    public EntProtoId Grip = "WGOniGrip";

    [DataField]
    public TimeSpan ReachTime = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan HoldTime = TimeSpan.FromSeconds(45);

    /// <summary>How long handing somebody over takes.</summary>
    [DataField]
    public TimeSpan PassTime = TimeSpan.FromSeconds(1);

    /// <summary>How long they have to go with the other hull once their grip breaks.</summary>
    [DataField]
    public TimeSpan ChoiceTime = TimeSpan.FromSeconds(4);

    /// <summary>The widest gap between the hulls, and how far it can stretch before they lose it, in tiles.</summary>
    [DataField]
    public float Gap = 2.5f;

    [DataField]
    public float Stretch = 0.8f;

    /// <summary>How fast the hulls may move past each other to begin, and before the grip breaks, in tiles a second.</summary>
    [DataField]
    public float StillSpeed = 0.5f;

    [DataField]
    public float BreakSpeed = 1.5f;

    /// <summary>The heaviest the lighter of the two hulls can be. A small freighter is about there.</summary>
    [DataField]
    public float MaxMass = 2500f;

    /// <summary>Stamina a second, and how much more at the moment the arms would give way.</summary>
    [DataField]
    public float Stamina = 3f;

    [DataField]
    public float PullStamina = 6f;

    [DataField]
    public ProtoId<AlertPrototype> HoldAlert = "WGOniSpanning";

    [DataField]
    public ProtoId<AlertPrototype> ChoiceAlert = "WGOniOtherHull";

    [DataField]
    public SoundSpecifier GrabSound = new SoundPathSpecifier("/Audio/Effects/metal_thud2.ogg", AudioParams.Default.WithVolume(3f));

    [DataField]
    public SoundSpecifier PassSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg");
}

/// <summary>Reach for the ship beside this one, or let go.</summary>
public sealed partial class WGOniSpanActionEvent : InstantActionEvent;

/// <summary>Both hulls are in hand, or not.</summary>
[Serializable, NetSerializable]
public sealed partial class WGOniSpanDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Somebody is across, or stayed.</summary>
[Serializable, NetSerializable]
public sealed partial class WGOniPassDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Let go of both ships.</summary>
public sealed partial class WGOniSpanLetGoAlertEvent : BaseAlertEvent;

/// <summary>Go with the other ship.</summary>
public sealed partial class WGOniOtherHullAlertEvent : BaseAlertEvent;
