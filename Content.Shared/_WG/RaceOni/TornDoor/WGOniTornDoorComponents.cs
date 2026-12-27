using Content.Shared.Damage.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.Stacks;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceOni.TornDoor;

/// <summary>Someone who can tear a dead airlock's door out of its frame and take it along.</summary>
[RegisterComponent]
public sealed partial class WGOniDoorTearerComponent : Component
{
    [DataField]
    public EntProtoId Door = "WGOniTornDoor";

    [DataField]
    public TimeSpan TearTime = TimeSpan.FromSeconds(6);

    /// <summary>How long it takes to pick a torn door up again.</summary>
    [DataField]
    public TimeSpan LiftTime = TimeSpan.FromSeconds(2);

    /// <summary>What tearing one out, or picking one up, costs. Tearing one out takes a breath on top.</summary>
    [DataField]
    public float Stamina = 30f;

    /// <summary>The share of their speed they keep behind a door.</summary>
    [DataField]
    public float Speed = 0.5f;

    /// <summary>How fast the door swings round to where they face, in degrees a second.</summary>
    [DataField]
    public float TurnSpeed = 120f;

    /// <summary>The width of what the door covers, in degrees.</summary>
    [DataField]
    public float Arc = 90f;

    /// <summary>What a shove with the door costs, how long it is seen coming, and the wait after it.</summary>
    [DataField]
    public float ShoveStamina = 12f;

    [DataField]
    public TimeSpan ShoveTime = TimeSpan.FromSeconds(0.5);

    [DataField]
    public TimeSpan ShoveCooldown = TimeSpan.FromSeconds(2);

    /// <summary>How far a shove reaches, and how far it moves people, in tiles.</summary>
    [DataField]
    public float ShoveReach = 1.6f;

    [DataField]
    public float ShoveDistance = 1f;

    [DataField]
    public float ShoveSpeed = 5f;

    [DataField]
    public SoundSpecifier StrainSound = new SoundPathSpecifier("/Audio/Effects/metal_scrape1.ogg", AudioParams.Default.WithVolume(6f).WithMaxDistance(30f));

    [DataField]
    public SoundSpecifier TearSound = new SoundPathSpecifier("/Audio/Effects/metal_crunch.ogg", AudioParams.Default.WithVolume(8f).WithMaxDistance(40f));

    [DataField]
    public SoundSpecifier DropSound = new SoundPathSpecifier("/Audio/Effects/metal_slam1.ogg", AudioParams.Default.WithVolume(4f).WithMaxDistance(20f));

    [DataField]
    public SoundSpecifier ShoveSound = new SoundPathSpecifier("/Audio/Effects/metal_slam3.ogg", AudioParams.Default.WithVolume(3f));
}

/// <summary>Someone who carries a torn door in front of them. It takes what comes from there.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGOniDoorBearerComponent : Component
{
    /// <summary>The container the door is held in.</summary>
    public const string ContainerId = "wg-oni-torn-door";

    /// <summary>Where the door faces, in the world. It lags behind its bearer.</summary>
    [DataField, AutoNetworkedField]
    public Angle Facing;

    [DataField, AutoNetworkedField]
    public float Speed = 1f;

    [ViewVariables]
    public EntityUid Door;

    /// <summary>When they can shove again.</summary>
    [ViewVariables]
    public TimeSpan ShoveReady;
}

/// <summary>A door torn out of an airlock, on someone's arms or on the floor as cover.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGOniTornDoorComponent : Component
{
    /// <summary>The airlock it came out of. It fits no other.</summary>
    [ViewVariables]
    public EntityUid Frame;

    /// <summary>What it looks like.</summary>
    [DataField, AutoNetworkedField]
    public EntProtoId? Look;

    /// <summary>Who carries it, if anyone.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Bearer;

    /// <summary>How near someone has to stand behind it to shoot over it, in tiles.</summary>
    [DataField]
    public float OverReach = 1.5f;

    /// <summary>What it stops while it is carried.</summary>
    [DataField]
    public HashSet<ProtoId<DamageTypePrototype>> Stops = new() { "Blunt", "Slash", "Piercing", "Heat" };

    /// <summary>The damage it takes for each point of stamina a shot would have cost its bearer.</summary>
    [DataField]
    public float StaminaWear = 0.5f;
}

/// <summary>
/// An airlock whose door was torn out. It stands open, whatever tells it to shut, until the door or a new one is put in.
/// A ship that is stored and called back has the door again, and the torn one isn't stored with it.
/// </summary>
[RegisterComponent, NetworkedComponent, UnsavedComponent]
public sealed partial class WGOniDoorlessComponent : Component
{
    [ViewVariables]
    public EntityUid Door;

    /// <summary>How long putting a door back takes.</summary>
    [DataField]
    public TimeSpan MendTime = TimeSpan.FromSeconds(10);

    /// <summary>How near the torn door has to lie to be put back, in tiles.</summary>
    [DataField]
    public float Reach = 2f;

    /// <summary>What a new door is made of when the old one is lost.</summary>
    [DataField]
    public ProtoId<StackPrototype> Material = "Steel";

    [DataField]
    public int Amount = 5;

    [DataField]
    public SoundSpecifier MendSound = new SoundPathSpecifier("/Audio/Items/deconstruct.ogg");
}

[Serializable, NetSerializable]
public sealed partial class WGOniTearDoorDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class WGOniLiftDoorDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class WGOniShoveDoorDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class WGOniMendDoorDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Sent when a player with a door in their arms presses the right mouse button.</summary>
[Serializable, NetSerializable]
public sealed class WGOniDoorShoveRequestEvent : EntityEventArgs;
