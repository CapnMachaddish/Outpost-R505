using Content.Shared._WG.RaceDiona;
using Content.Shared.Whitelist;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDiona;

/// <summary>A body with room for more than one mind.</summary>
[RegisterComponent, Access(typeof(WGCouncilSystem), Other = AccessPermissions.Read)]
public sealed partial class WGCouncilComponent : Component
{
    public const string Container = "wg-council";

    [DataField]
    public EntProtoId Seat = "WGCouncilSeat";

    /// <summary>A seat no ghost can take, for whoever had the body.</summary>
    [DataField]
    public EntProtoId OwnSeat = "WGCouncilOwnSeat";

    [DataField]
    public TimeSpan HushTime = TimeSpan.FromMinutes(5);

    /// <summary>How long after a fight no seat opens and the body doesn't change hands.</summary>
    [DataField]
    public TimeSpan FightWait = TimeSpan.FromMinutes(5);

    /// <summary>How long after its death a player gets neither a seat nor a body.</summary>
    [DataField]
    public TimeSpan DeathWait = TimeSpan.FromMinutes(30);

    [DataField]
    public TimeSpan OfferTime = TimeSpan.FromSeconds(45);

    /// <summary>For how many minutes the body can be lent. 0 is until it is taken back.</summary>
    [DataField]
    public List<int> Times = [5, 15, 30, 0];

    /// <summary>Consoles and devices that act for a person: banks, boxes, shipyards, orders, contracts, PDAs.</summary>
    [DataField]
    public EntityWhitelist? Personal;

    [ViewVariables]
    public Dictionary<WGNymphPart, EntityUid> Seats = new();

    /// <summary>Speech goes to the council alone.</summary>
    [ViewVariables]
    public bool Inward;

    [ViewVariables]
    public TimeSpan LastHurt = TimeSpan.MinValue;

    /// <summary>The player whose character this is, once the body has been handed to anyone.</summary>
    [ViewVariables]
    public NetUserId? OwnerUser;

    /// <summary>While the body is lent: where its owner sits, whose seat has it, and until when.</summary>
    [ViewVariables]
    public EntityUid? LenderSeat;

    [ViewVariables]
    public EntityUid? BorrowerSeat;

    [ViewVariables]
    public TimeSpan? LentUntil;

    /// <summary>The seat of whoever gave the body away for good, and whether it has to go back to them.</summary>
    [ViewVariables]
    public EntityUid? Former;

    [ViewVariables]
    public bool Orphaned;

    /// <summary>The mind that left it so.</summary>
    [ViewVariables]
    public EntityUid LeftBy;

    /// <summary>An offer of the body that hasn't been answered.</summary>
    [ViewVariables]
    public WGNymphPart? OfferedTo;

    [ViewVariables]
    public int OfferedMinutes;

    [ViewVariables]
    public bool OfferedForGood;

    [ViewVariables]
    public TimeSpan OfferUntil;
}

/// <summary>A place for a mind inside a body. It sees and hears from there, and has no hands.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGCouncilSystem), Other = AccessPermissions.Read)]
public sealed partial class WGCouncilSeatComponent : Component
{
    [DataField]
    public List<EntProtoId> Actions = new();

    [DataField]
    public EntProtoId TakeBackAction = "WGActionCouncilTakeBack";

    [ViewVariables]
    public EntityUid Body;

    /// <summary>Which mind it is, or null for the one who lent the body and has it back any time.</summary>
    [ViewVariables]
    public WGNymphPart? Part;

    /// <summary>Whether it speaks through the mouth, and not inside the head.</summary>
    [ViewVariables]
    public bool Aloud;

    [ViewVariables]
    public TimeSpan HushedUntil;

    /// <summary>Whether its mind walks the nymph when that is sent out.</summary>
    [ViewVariables]
    public bool Walks;

    /// <summary>The nymph its mind is in now.</summary>
    [ViewVariables]
    public EntityUid? Nymph;
}

/// <summary>A nymph that a mind of the council walks.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGCouncilSystem))]
public sealed partial class WGWalkedNymphComponent : Component
{
    [ViewVariables]
    public EntityUid Seat;
}

/// <summary>Raised on a body that is about to be put away in cryosleep, while it and everyone in it are still where they were.</summary>
[ByRefEvent]
public readonly record struct WGCryoStoringEvent;

/// <summary>Raised on a Diona when a nymph has climbed down. Handled, somebody else than its player walks it.</summary>
[ByRefEvent]
public record struct WGNymphSentEvent(EntityUid Nymph, WGNymphPart Part, bool Handled = false);

/// <summary>Raised on a Diona that takes its nymph back, so that whoever walks it can leave.</summary>
[ByRefEvent]
public readonly record struct WGNymphRecallEvent(EntityUid Nymph);
