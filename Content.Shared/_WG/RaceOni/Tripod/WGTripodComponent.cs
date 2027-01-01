using Content.Shared.Alert;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceOni.Tripod;

/// <summary>Someone heavy enough to plant their feet and be the mount for a long gun, their own or a friend's.</summary>
[RegisterComponent]
public sealed partial class WGTripodComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionTripod";

    [DataField]
    public EntityUid? ActionEntity;

    /// <summary>The question a friend gets when offered the shoulder.</summary>
    [DataField]
    public ProtoId<AlertPrototype> Offer = "WGTripodOffer";

    [DataField]
    public TimeSpan OfferTime = TimeSpan.FromSeconds(15);

    [DataField]
    public TimeSpan PlantTime = TimeSpan.FromSeconds(1.5);

    [DataField]
    public TimeSpan StandTime = TimeSpan.FromSeconds(1);

    /// <summary>The spread factor while planted, in place of the body's own.</summary>
    [DataField]
    public float Spread = 1.5f;

    /// <summary>Degrees a second a planted body turns: a quarter of a full turn.</summary>
    [DataField]
    public float TurnSpeed = 90f;

    /// <summary>Width, in degrees, of the cone ahead a planted body can fire into.</summary>
    [DataField]
    public float FireArc = 60f;

    /// <summary>What a friend's gun kicks on this shoulder, next to in their own hands.</summary>
    [DataField]
    public float FriendKick = 0.5f;

    /// <summary>How near a friend has to stand, in tiles.</summary>
    [DataField]
    public float FriendRange = 1.5f;

    /// <summary>The wait after being knocked out of it.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(10);

    /// <summary>When they can plant their feet again.</summary>
    [ViewVariables]
    public TimeSpan Ready;
}
