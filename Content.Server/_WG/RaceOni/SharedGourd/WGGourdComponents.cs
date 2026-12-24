using Content.Shared._WG.RaceOni.SharedGourd;
using Content.Shared.Alert;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceOni.SharedGourd;

/// <summary>A gourd. Sake left in it gets better with the hours: in taste and comfort, never in strength.</summary>
[RegisterComponent]
public sealed partial class WGSakeGourdComponent : Component
{
    [DataField]
    public string Solution = "drink";

    /// <summary>Ordinary sake, and what it turns into in here.</summary>
    [DataField]
    public ProtoId<ReagentPrototype> Fresh = "Sake";

    [DataField]
    public ProtoId<ReagentPrototype> Kept = "WGGourdSake";

    /// <summary>How long the sake in it has been left alone, in seconds. Topping it up brings that down by what is added.</summary>
    [DataField]
    public float Age;

    /// <summary>The seconds after which it is smooth, mellow and fine.</summary>
    [DataField]
    public List<float> Stages = new() { 1800f, 3600f, 7200f };

    /// <summary>How much was in it when last looked at.</summary>
    [DataField]
    public FixedPoint2 Volume;

    /// <summary>What a cup takes out of it.</summary>
    [DataField]
    public FixedPoint2 Cup = 10;

    /// <summary>Comfort a cup gives, and what each stage of age adds.</summary>
    [DataField]
    public float Comfort = 5f;

    [DataField]
    public float StageComfort = 3f;
}

/// <summary>Someone who pours for others from a gourd they hold.</summary>
[RegisterComponent]
public sealed partial class WGSakeHostComponent : Component
{
    [DataField]
    public ProtoId<AlertPrototype> Offer = "WGSakeOffer";

    [DataField]
    public TimeSpan OfferTime = TimeSpan.FromSeconds(20);

    /// <summary>How long the two sit or stand together for it to count.</summary>
    [DataField]
    public TimeSpan ShareTime = TimeSpan.FromMinutes(1);

    /// <summary>How long those who drank together feel for each other.</summary>
    [DataField]
    public TimeSpan BondTime = TimeSpan.FromMinutes(30);

    /// <summary>The most people one host drinks with at a time.</summary>
    [DataField]
    public int MaxGuests = 4;

    /// <summary>How near they stay, in tiles.</summary>
    [DataField]
    public float Range = 3f;
}

/// <summary>Someone who took a cup and is drinking it with their host.</summary>
[RegisterComponent]
public sealed partial class WGTakingCupComponent : Component
{
    [ViewVariables]
    public EntityUid Host;

    [ViewVariables]
    public TimeSpan Done;
}

/// <summary>Those who drank together, each by the player who agreed to it.</summary>
public sealed class WGSakeCircle
{
    public readonly EntityUid Host;
    public readonly List<WGSakeMember> Members = new();

    public WGSakeCircle(EntityUid host)
    {
        Host = host;
    }
}

public sealed class WGSakeMember
{
    public EntityUid Body;
    public NetUserId User;
    public TimeSpan Until;

    /// <summary>Whether they were down at the last look, so the others are told once.</summary>
    public bool Down;
}

/// <summary>Someone who drank with others lately.</summary>
[RegisterComponent]
public sealed partial class WGDrankTogetherComponent : Component
{
    [ViewVariables]
    public WGSakeCircle? Circle;

    /// <summary>Whether they had no sense for downed friends before, so it goes when this does.</summary>
    [ViewVariables]
    public bool OwnSense;

    /// <summary>Those they only feel for because of the sake.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Felt = new();
}
