using System.Linq;
using Content.Server._WG.PlayerAsk;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Alert;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.HelmLink;

public sealed partial class WGHelmLinkSystem
{
    private static readonly ProtoId<AlertPrototype> LeaveAlert = "WGHelmLeaveAsk";
    private static readonly TimeSpan AskTime = TimeSpan.FromSeconds(60);

    private void InitializeLeave()
    {
        SubscribeLocalEvent<WGHelmAskComponent, WGAskAcceptedEvent>(OnLeaveGiven);
    }

    /// <summary>
    /// Whether this player may plug into the ship: it is theirs, or an owner gave them leave this round and still owns it. Leave
    /// belongs to the player, not to the body they had when they asked.
    /// </summary>
    public bool HasLeave(EntityUid pilot, EntityUid ship)
    {
        if (_access.IsOwner(pilot, ship))
            return true;

        return TryComp<ActorComponent>(pilot, out var actor)
               && TryComp<WGShipLeaveComponent>(ship, out var leave)
               && leave.Given.TryGetValue(actor.PlayerSession.UserId, out var given)
               && TryComp<WGShipAccessComponent>(ship, out var access)
               && (access.OwnerUsers.Contains(given.Giver) || access.OwnerKeys.Any(given.Keys.Contains));
    }

    /// <summary>Whether the ship is locked and the card they carry isn't one it takes.</summary>
    private bool LockedOut(EntityUid pilot, Entity<WGShipAccessComponent> ship)
    {
        var access = ship.Comp;
        if (!access.Locked || access.Mode == WGShipAccessMode.Public || _access.IsOwner(pilot, ship))
            return false;

        if (access.Mode == WGShipAccessMode.Faction && _access.IsFactionGrid(ship, out var levels)
            && _reader.FindAccessTags(pilot).Any(tag => levels.Contains(tag)))
            return false;

        if (!_access.TryGetCard(pilot, out var card) || !_access.TryGetKey(card, out var key))
            return true;

        return !_access.TryGetEntry(access, key, out _)
               && !(access.Mode == WGShipAccessMode.Crew && access.CrewKeys.Contains(key))
               && !(access.Mode == WGShipAccessMode.Company && access.CompanyKeys.Contains(key));
    }

    /// <summary>Asks every owner of the ship who is around. One yes is enough.</summary>
    public bool AskForLeave(EntityUid pilot, EntityUid ship)
    {
        var asked = false;
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } owner || owner == pilot || !_access.IsOwner(owner, ship)
                || !_ask.TryAsk(pilot, owner, LeaveAlert, AskTime, queue: true))
                continue;

            asked = true;

            // The popup is short enough not to run under the alert it points to. Chat has the whole of it.
            var who = Identity.Entity(pilot, EntityManager);
            RaiseNetworkEvent(new PopupEntityEvent(Loc.GetString("wg-helm-ask", ("pilot", who)), PopupType.Large, GetNetEntity(owner)) { WgInChat = true }, owner);
            _chatManager.DispatchServerMessage(session, Loc.GetString("wg-helm-ask-chat", ("pilot", who), ("ship", Name(ship))));
        }

        if (asked)
            EnsureComp<WGHelmAskComponent>(pilot).Ship = ship;

        Say(pilot, asked ? "wg-helm-ask-sent" : "wg-helm-ask-none");
        return asked;
    }

    private void OnLeaveGiven(Entity<WGHelmAskComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != LeaveAlert)
            return;

        var ship = ent.Comp.Ship;
        if (TerminatingOrDeleted(ship) || !_access.IsOwner(args.Asked, ship) || !TryComp<WGShipAccessComponent>(ship, out var access)
            || !TryComp<ActorComponent>(ent, out var taker) || !TryComp<ActorComponent>(args.Asked, out var giver))
        {
            Say(args.Asked, "wg-helm-ask-late");
            return;
        }

        EnsureComp<WGShipLeaveComponent>(ship).Given[taker.PlayerSession.UserId] =
            new WGShipLeave(giver.PlayerSession.UserId, new List<WGShipAccessKey>(access.OwnerKeys));
        RemComp(ent, ent.Comp);
        Say(ent, "wg-helm-ask-yes", PopupType.Medium);
        Say(args.Asked, "wg-helm-ask-given");
    }

    /// <summary>Takes a player's leave back.</summary>
    public void TakeLeave(EntityUid pilot, EntityUid ship)
    {
        if (TryComp<ActorComponent>(pilot, out var actor) && TryComp<WGShipLeaveComponent>(ship, out var leave))
            leave.Given.Remove(actor.PlayerSession.UserId);
    }
}
