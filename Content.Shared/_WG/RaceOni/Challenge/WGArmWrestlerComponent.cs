using Content.Shared.Alert;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceOni.Challenge;

/// <summary>Someone who calls people out to arm wrestle.</summary>
[RegisterComponent]
public sealed partial class WGArmWrestlerComponent : Component
{
    [DataField]
    public ProtoId<AlertPrototype> Offer = "WGArmWrestleOffer";

    [DataField]
    public TimeSpan OfferTime = TimeSpan.FromSeconds(15);

    /// <summary>How long the game takes.</summary>
    [DataField]
    public TimeSpan GameTime = TimeSpan.FromSeconds(20);

    /// <summary>Stamina a whole game costs each of the two.</summary>
    [DataField]
    public float Stamina = 30f;

    /// <summary>How near the two have to be, in tiles.</summary>
    [DataField]
    public float Range = 1.5f;

    /// <summary>How long two who finished a game wait before they can have another, whoever won.</summary>
    [DataField]
    public TimeSpan Mercy = TimeSpan.FromMinutes(10);

    /// <summary>Comfort the winner gets.</summary>
    [DataField]
    public float Comfort = 5f;

    /// <summary>Whoever was called out last, and until when they can answer. One at a time.</summary>
    [ViewVariables]
    public EntityUid? Asked;

    [ViewVariables]
    public TimeSpan AskedUntil;
}
