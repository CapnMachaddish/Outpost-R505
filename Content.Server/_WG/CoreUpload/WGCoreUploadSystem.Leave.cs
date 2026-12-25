using System.Linq;
using Content.Server._WG.HelmLink;
using Content.Server._WG.PlayerAsk;
using Content.Server.Chat.Managers;
using Content.Shared._WG.CoreUpload;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Alert;
using Content.Shared.IdentityManagement;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.CoreUpload;

public sealed partial class WGCoreUploadSystem
{
    private static readonly ProtoId<AlertPrototype> LeaveAlert = "WGCoreLeaveAsk";
    private static readonly TimeSpan AskTime = TimeSpan.FromSeconds(60);

    [Dependency] private IChatManager _chat = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    private void InitializeLeave()
    {
        SubscribeLocalEvent<WGCoreAskComponent, WGAskAcceptedEvent>(OnLeaveGiven);
    }

    /// <summary>Whether a ship's owner still has to be asked. A core on a station or a wreck has no owner to ask.</summary>
    private bool NeedsLeave(EntityUid body, EntityUid core, out EntityUid ship)
    {
        ship = Transform(core).GridUid ?? default;
        return HasComp<WGShipAccessComponent>(ship) && !HasLeave(body, ship);
    }

    /// <summary>Whether this player may move into the ship's core: it is theirs, or an owner gave them leave this round and still owns it.</summary>
    public bool HasLeave(EntityUid body, EntityUid ship)
    {
        if (_access.IsOwner(body, ship))
            return true;

        return TryComp<ActorComponent>(body, out var actor)
               && TryComp<WGCoreLeaveComponent>(ship, out var leave)
               && leave.Given.TryGetValue(actor.PlayerSession.UserId, out var given)
               && TryComp<WGShipAccessComponent>(ship, out var access)
               && (access.OwnerUsers.Contains(given.Giver) || access.OwnerKeys.Any(given.Keys.Contains));
    }

    /// <summary>Asks every owner of the ship who is around. One yes is enough.</summary>
    private void AskForLeave(EntityUid body, EntityUid ship)
    {
        var asked = false;
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } owner || owner == body || !_access.IsOwner(owner, ship)
                || !_ask.TryAsk(body, owner, LeaveAlert, AskTime, queue: true))
                continue;

            asked = true;
            var who = Identity.Entity(body, EntityManager);
            RaiseNetworkEvent(new PopupEntityEvent(Loc.GetString("wg-core-ask", ("body", who)), PopupType.Large, GetNetEntity(owner)) { WgInChat = true }, owner);
            _chat.DispatchServerMessage(session, Loc.GetString("wg-core-ask-chat", ("body", who), ("ship", Name(ship))));
        }

        if (asked)
            EnsureComp<WGCoreAskComponent>(body).Ship = ship;

        _ready.Tell(body, asked ? "wg-core-ask-sent" : "wg-core-ask-none");
    }

    private void OnLeaveGiven(Entity<WGCoreAskComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != LeaveAlert)
            return;

        var ship = ent.Comp.Ship;
        if (TerminatingOrDeleted(ship) || !_access.IsOwner(args.Asked, ship) || !TryComp<WGShipAccessComponent>(ship, out var access)
            || !TryComp<ActorComponent>(ent, out var taker) || !TryComp<ActorComponent>(args.Asked, out var giver))
        {
            _ready.Tell(args.Asked, "wg-core-ask-late");
            return;
        }

        EnsureComp<WGCoreLeaveComponent>(ship).Given[taker.PlayerSession.UserId] =
            new WGShipLeave(giver.PlayerSession.UserId, new List<WGShipAccessKey>(access.OwnerKeys));
        RemComp(ent, ent.Comp);
        _ready.Tell(ent, "wg-core-ask-yes", PopupType.Medium);
        _ready.Tell(args.Asked, "wg-core-ask-given");
    }

    /// <summary>The ship's owner sends someone back to their body, and their leave goes with it.</summary>
    public bool SendHome(EntityUid brain, EntityUid owner)
    {
        if (TerminatingOrDeleted(brain) || !TryComp<WGCoreMindComponent>(brain, out var comp)
            || Transform(comp.Core).GridUid is not { } ship || !_access.IsOwner(owner, ship))
            return false;

        if (!CanLiveIn(comp.Body))
        {
            _ready.Tell(owner, "wg-core-refuse-no-body");
            return false;
        }

        if (TryComp<MindComponent>(comp.Mind, out var mind) && mind.UserId is { } user && TryComp<WGCoreLeaveComponent>(ship, out var leave))
            leave.Given.Remove(user);

        return ComeHome((brain, comp), "wg-core-home-sent");
    }
}
