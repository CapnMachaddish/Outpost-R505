using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceOni.Ring;

/// <summary>What the loser of a bout owes. Both agree on it before the bell.</summary>
[Serializable, NetSerializable]
public enum WGOniForfeit : byte
{
    /// <summary>Carries the winner once around the room.</summary>
    Carry,

    /// <summary>Serves the winner at the bar.</summary>
    Serve,

    /// <summary>Calls the winner by a title they choose.</summary>
    Title,
}

/// <summary>Someone who draws a ring on the floor and settles things in it. One of any two in a ring has this.</summary>
[RegisterComponent]
public sealed partial class WGOniRingFighterComponent : Component
{
    [DataField]
    public EntProtoId Ring = "WGOniRing";

    [DataField]
    public Dictionary<WGOniForfeit, ProtoId<AlertPrototype>> Offers = new()
    {
        [WGOniForfeit.Carry] = "WGOniRingOfferCarry",
        [WGOniForfeit.Serve] = "WGOniRingOfferServe",
        [WGOniForfeit.Title] = "WGOniRingOfferTitle",
    };

    /// <summary>How long drawing the ring takes.</summary>
    [DataField]
    public TimeSpan DrawTime = TimeSpan.FromSeconds(3);

    /// <summary>How long someone called into the ring has to answer.</summary>
    [DataField]
    public TimeSpan OfferTime = TimeSpan.FromSeconds(20);

    /// <summary>How long after a call went unanswered the same caller waits before they call the same person again.</summary>
    [DataField]
    public TimeSpan CallWait = TimeSpan.FromMinutes(1);

    /// <summary>The time between the bows and the bell, to get into the ring.</summary>
    [DataField]
    public TimeSpan BowTime = TimeSpan.FromSeconds(4);

    [DataField]
    public TimeSpan BoutTime = TimeSpan.FromSeconds(90);

    /// <summary>How long blows already on their way stay harmless once it is decided.</summary>
    [DataField]
    public TimeSpan StandDown = TimeSpan.FromSeconds(2);

    /// <summary>How long the same two wait for the next one, whoever won.</summary>
    [DataField]
    public TimeSpan Mercy = TimeSpan.FromMinutes(10);

    /// <summary>How long a forfeit is owed before it is forgotten.</summary>
    [DataField]
    public TimeSpan OwedTime = TimeSpan.FromMinutes(5);

    /// <summary>How long a title, or the word that somebody wouldn't pay, shows on people.</summary>
    [DataField]
    public TimeSpan TitleTime = TimeSpan.FromMinutes(10);

    /// <summary>How far a loser carries the winner, in tiles.</summary>
    [DataField]
    public float CarryDistance = 14f;

    /// <summary>The share of their stamina each needs left to begin.</summary>
    [DataField]
    public float Fresh = 0.5f;

    [DataField]
    public SoundSpecifier Bell = new SoundPathSpecifier("/Audio/Weapons/boxingbell.ogg", AudioParams.Default.WithVolume(4f));
}

/// <summary>A ring drawn on the floor.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGOniRingComponent : Component
{
    /// <summary>From the middle to the line, in tiles.</summary>
    [DataField, AutoNetworkedField]
    public float Radius = 2.5f;

    /// <summary>Whether a bout is on in it.</summary>
    [DataField, AutoNetworkedField]
    public bool Live;
}

/// <summary>
/// One of two people in a ring. A blow from the other one, with bare hands or a training weapon, leaves no wound. It
/// protects from nothing and nobody else.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGOniBoutComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public EntityUid Opponent;

    /// <summary>Whether the bell has rung, and blows cost stamina.</summary>
    [ViewVariables, AutoNetworkedField]
    public bool Live;

    /// <summary>One hand behind the back: light blows only, for an Oni whose opponent isn't one.</summary>
    [ViewVariables, AutoNetworkedField]
    public bool Handicapped;

    /// <summary>When the opponent last cost them stamina, so that a stun that follows from it counts. Only the server knows.</summary>
    [ViewVariables]
    public TimeSpan TiredByOpponent;

    /// <summary>When this goes away, once the bout is decided. Only the server knows.</summary>
    [ViewVariables]
    public TimeSpan? Ends;
}

/// <summary>A weapon made for practice, which two people can take into a ring if both have the same kind.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGOniTrainingWeaponComponent : Component
{
    [DataField(required: true)]
    public string Kind = string.Empty;
}

/// <summary>A ring was drawn on the floor, or not.</summary>
[Serializable, NetSerializable]
public sealed partial class WGOniDrawRingDoAfterEvent : SimpleDoAfterEvent
{
    [DataField]
    public WGOniForfeit Forfeit;
}

/// <summary>The loser won't pay the forfeit.</summary>
public sealed partial class WGOniRefuseForfeitAlertEvent : BaseAlertEvent;

/// <summary>The winner calls the forfeit paid, or chooses the title.</summary>
public sealed partial class WGOniSettleForfeitAlertEvent : BaseAlertEvent;

/// <summary>Someone puts down the title they won.</summary>
public sealed partial class WGOniDropTitleAlertEvent : BaseAlertEvent;
