using System.Numerics;
using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceOni.ThrowMe;

/// <summary>Someone who can lift a willing friend and throw them a long way.</summary>
[RegisterComponent]
public sealed partial class WGOniThrowerComponent : Component
{
    [DataField]
    public TimeSpan LiftTime = TimeSpan.FromSeconds(2);

    /// <summary>How long the aim has to rest near one spot before a throw.</summary>
    [DataField]
    public TimeSpan AimTime = TimeSpan.FromSeconds(1);

    /// <summary>How long a friend can be held up at all.</summary>
    [DataField]
    public TimeSpan HoldTime = TimeSpan.FromSeconds(20);

    /// <summary>How long an offer, or someone's own wish to fly, waits for an answer.</summary>
    [DataField]
    public TimeSpan OfferTime = TimeSpan.FromSeconds(15);

    /// <summary>How long the warning about open space waits for one.</summary>
    [DataField]
    public TimeSpan WarnTime = TimeSpan.FromSeconds(10);

    /// <summary>How long the same person waits before they can fly again, whoever throws them.</summary>
    [DataField]
    public TimeSpan Rest = TimeSpan.FromMinutes(1);

    /// <summary>How long after landing they can't shoot.</summary>
    [DataField]
    public TimeSpan Dizzy = TimeSpan.FromSeconds(1);

    /// <summary>How near the friend has to stand, in tiles.</summary>
    [DataField]
    public float Reach = 1.5f;

    /// <summary>How far they fly at most, in tiles.</summary>
    [DataField]
    public float Range = 10f;

    /// <summary>How fast, in tiles a second.</summary>
    [DataField]
    public float Speed = 10f;

    /// <summary>What a throw costs without a breath to spend on it.</summary>
    [DataField]
    public float Stamina = 40f;

    /// <summary>Offers a friend a throw.</summary>
    [DataField]
    public ProtoId<AlertPrototype> Offer = "WGOniThrowOffer";

    /// <summary>Tells the thrower that someone wants to fly.</summary>
    [DataField]
    public ProtoId<AlertPrototype> Wish = "WGOniThrowWish";

    /// <summary>Warns of open space, with and without a sealed suit and running air.</summary>
    [DataField]
    public ProtoId<AlertPrototype> SpaceSealed = "WGOniThrowSpaceSealed";

    [DataField]
    public ProtoId<AlertPrototype> SpaceBare = "WGOniThrowSpaceBare";

    [DataField]
    public SoundSpecifier LiftSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg", AudioParams.Default.WithVolume(1f));

    [DataField]
    public SoundSpecifier ThrowSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg", AudioParams.Default.WithVolume(5f).WithPitchScale(0.75f));
}

/// <summary>Someone holding a friend over their head. Where the friend would land is shown to everyone.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGOniLiftingComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public EntityUid Friend;

    /// <summary>Where the friend would land, or where they leave sight. Null while nobody aims or there is no room.</summary>
    [ViewVariables, AutoNetworkedField]
    public EntityCoordinates? Spot;

    /// <summary>Whether the way leads over open space.</summary>
    [ViewVariables, AutoNetworkedField]
    public bool Open;

    /// <summary>The rest is the server's own. Where the thrower points, as seen from the deck they stand on.</summary>
    [ViewVariables]
    public EntityCoordinates? Aim;

    /// <summary>The spot the aim came to rest at, seen from the same deck, and since when it counts.</summary>
    [ViewVariables]
    public Vector2 Settled;

    [ViewVariables]
    public TimeSpan ReadyAt;

    /// <summary>Whether the thrower let go, and the throw waits for the aim to have settled.</summary>
    [ViewVariables]
    public bool Released;

    /// <summary>Until when the friend is asked about open space. The aim holds still until they answer.</summary>
    [ViewVariables]
    public TimeSpan? Asking;

    [ViewVariables]
    public TimeSpan DownAt;
}

/// <summary>Someone held over another's head.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGOniLiftedComponent : Component
{
    /// <summary>Who holds them. Only the server knows.</summary>
    [ViewVariables]
    public EntityUid Thrower;
}

/// <summary>Someone who was thrown by an Oni: in the air at first, then dizzy, then waiting for the next time.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class WGOniFlownComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public bool Flying;

    [ViewVariables, AutoNetworkedField, AutoPausedField]
    public TimeSpan DizzyUntil;

    /// <summary>When they can fly again.</summary>
    [ViewVariables, AutoPausedField]
    public TimeSpan Rested;

    /// <summary>How long they stay dizzy once they land.</summary>
    [ViewVariables]
    public TimeSpan Dizzy;

    /// <summary>When the flight is over at the latest.</summary>
    [ViewVariables, AutoPausedField]
    public TimeSpan Lands;

    /// <summary>Where they land. Null when nothing is there to land on.</summary>
    [ViewVariables]
    public EntityCoordinates? Spot;

    /// <summary>What each part of the body bumped into before it flew over tables, to give back.</summary>
    [ViewVariables]
    public Dictionary<string, int> Masks = new();

    /// <summary>When a guard raised for them on landing comes down again.</summary>
    [ViewVariables, AutoPausedField]
    public TimeSpan? GuardUntil;
}

/// <summary>Someone who asked an Oni to throw them.</summary>
[RegisterComponent]
public sealed partial class WGOniThrowWishComponent : Component
{
    [ViewVariables]
    public EntityUid Thrower;
}

/// <summary>A friend is up, or was put down before that.</summary>
[Serializable, NetSerializable]
public sealed partial class WGOniLiftDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Put a friend down, or get down.</summary>
public sealed partial class WGOniPutDownAlertEvent : BaseAlertEvent;

/// <summary>Sent while a player holds the button to aim, with where they point.</summary>
[Serializable, NetSerializable]
public sealed class WGOniThrowAimEvent(NetCoordinates at) : EntityEventArgs
{
    public readonly NetCoordinates At = at;
}

/// <summary>Sent when a player lets go of the button, with where they point.</summary>
[Serializable, NetSerializable]
public sealed class WGOniThrowReleaseEvent(NetCoordinates at) : EntityEventArgs
{
    public readonly NetCoordinates At = at;
}
