using Content.Shared.Alert;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceFeroxi.FinTow;

/// <summary>A swimmer strong enough to tow someone else through deep water by the fin.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGFinTowComponent : Component
{
    [DataField]
    public ProtoId<AlertPrototype> OfferAlert = "WGFinTowOffer";

    /// <summary>Shown to both while the tow lasts. A click lets go.</summary>
    [DataField]
    public ProtoId<AlertPrototype> HoldAlert = "WGFinTowHold";

    [DataField]
    public TimeSpan OfferTime = TimeSpan.FromSeconds(15);

    /// <summary>How close someone has to be to take hold, in tiles.</summary>
    [DataField]
    public float Range = 2f;

    /// <summary>How fast the swimmer is with someone in tow, next to its usual speed.</summary>
    [DataField]
    public float Speed = 0.75f;

    /// <summary>What swimming costs with someone in tow, next to the usual.</summary>
    [DataField]
    public float Effort = 2f;

    [ViewVariables]
    public EntityUid? Passenger;

    /// <summary>Until when the two may be apart, as they change level one after the other.</summary>
    [ViewVariables, AutoPausedField]
    public TimeSpan CrossingUntil;
}

/// <summary>Someone who holds on to a fin.</summary>
[RegisterComponent]
public sealed partial class WGFinPassengerComponent : Component
{
    [ViewVariables]
    public EntityUid Tower;

    /// <summary>The player who took hold. Nobody else has agreed to it.</summary>
    [ViewVariables]
    public NetUserId? User;

    /// <summary>Whether that player is gone for now, and can't let go.</summary>
    [ViewVariables]
    public bool Away;

    /// <summary>Whether both have been told that the air is running out.</summary>
    [ViewVariables]
    public bool Warned;
}
