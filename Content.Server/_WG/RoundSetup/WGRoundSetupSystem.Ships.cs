using System.Linq;
using Content.Server._WG.Companies;
using Content.Server._WG.Shipyard;
using Content.Server.Shuttles.Components;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.RoundSetup;
using Content.Shared._WG.ShipAccess;
using Content.Server.GameTicking;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Network;
using Robust.Shared.Enums;

namespace Content.Server._WG.RoundSetup;

public sealed partial class WGRoundSetupSystem
{
    private sealed record ShipChange(int Id, NetUserId Host, NetUserId Owner, EntityUid Ship);
    private int _nextShipChangeId;

    /// <summary>Uses an explicit replacement before either original scenario's ship.</summary>
    private IReadOnlyCollection<EntityUid> CrewGrids(Lobby lobby) => _ships.HasAssignedShip(lobby.Id) || WGRoundSetupPolicy.IsShip(lobby.Scenario) ||
        WGRoundSetupPolicy.IsFormed(lobby.Scenario)
        ? _ships.GetActiveGrids(lobby.Id)
        : lobby.Scenario == WGRoundScenario.Doomed ? _doomed.GetGrids(lobby.Id) : _crash.GetGrids(lobby.Id);

    private WGRoundSetupShip? CurrentShip(Lobby lobby) => CrewGrids(lobby)
        .Select(grid => _ships.SnapshotShip(grid)).FirstOrDefault(ship => ship != null);

    /// <summary>Only a spawned member's worn ID may offer a replacement, using the existing deed as authority.</summary>
    private bool TryAssignedShip(Lobby lobby, ICommonSession session, out EntityUid grid, out string error)
    {
        grid = default;
        error = "wg-round-setup-assign-ship-leader";
        if (!lobby.Started || _ticker.RunLevel != GameRunLevel.InRound || session.Status != SessionStatus.InGame ||
            !lobby.Members.TryGetValue(session.UserId, out var member) || !member.Spawned)
            return false;
        error = "wg-round-setup-assign-ship-deed";
        // An AI out in a cyborg left its ship's deed in its core.
        if (session.AttachedEntity is not { } driven ||
            !_shipCredentials.TryGetWornCard(CompOrNull<AiRemoteControllerComponent>(driven)?.AiHolder is { } ai && !TerminatingOrDeleted(ai) ? ai : driven, out var card) ||
            !TryComp<ShuttleDeedComponent>(card, out var deed) || deed.ShuttleUid is not { } assigned)
            return false;
        error = "wg-round-setup-assign-ship-gone";
        if (TerminatingOrDeleted(assigned) || !HasComp<ShuttleComponent>(assigned) || !HasComp<MapGridComponent>(assigned))
            return false;
        grid = assigned;
        error = "wg-round-setup-assign-ship-current";
        if (CrewGrids(lobby).Contains(grid))
            return false;
        error = "wg-round-setup-assign-ship-other-crew";
        if (ShipClaims(lobby, assigned).Any(other => KeepsClaim(other, assigned, session.UserId)))
            return false;
        error = "wg-round-setup-assign-ship-faction";
        if (lobby.Faction == WGCrewFaction.None ? _shipCredentials.IsFactionGrid(grid, out _) :
            !TryComp<CompanyComponent>(grid, out var company) || company.CompanyName.Id != WGFactionCrewPolicy.Company(lobby.Faction))
            return false;
        error = string.Empty;
        return true;
    }

    /// <summary>The other crews a ship is bound to, as their crew ship or through its crew access.</summary>
    private IEnumerable<Lobby> ShipClaims(Lobby lobby, EntityUid grid)
    {
        var linked = CompOrNull<WGShipAccessComponent>(grid)?.CrewId;
        return _lobbies.Values.Where(other => other.Id != lobby.Id && (other.Id == linked || CrewGrids(other).Contains(grid)));
    }

    /// <summary>
    /// Whether a crew still holds a ship against a deed holder outside it: they aren't its registered owner, so the card
    /// may be taken or lent; a spawned member wears the ship's deed too; it is company property; or it is the hull of a
    /// crash or doomed start.
    /// </summary>
    private bool KeepsClaim(Lobby crew, EntityUid grid, NetUserId holder)
    {
        if (!TryComp<ShipOwnershipComponent>(grid, out var ownership) || ownership.OwnerUserId != holder)
            return true;
        if (HasComp<WGCompanyHangarShipComponent>(grid) || CrewGrids(crew).Contains(grid) && !_ships.GetActiveGrids(crew.Id).Contains(grid))
            return true;
        return crew.Members.Values.Any(member => member.Spawned && member.Body is { } body && !TerminatingOrDeleted(body) &&
            _shipCredentials.TryGetWornCard(body, out var card) && TryComp<ShuttleDeedComponent>(card, out var deed) && deed.ShuttleUid == grid);
    }

    /// <summary>
    /// A ship its owner unassigned from their ID stops being any crew's ship, so nobody else arrives aboard it. A crew
    /// keeps it on the same terms as against an owner who left: see <see cref="KeepsClaim"/>.
    /// </summary>
    private void OnDeedUnassigned(ref ShipDeedUnassignedEvent args)
    {
        if (!TryComp<ActorComponent>(args.Actor, out var actor) || TerminatingOrDeleted(args.Shuttle))
            return;

        var grid = args.Shuttle;
        foreach (var lobby in _lobbies.Values.Where(lobby => lobby.Started && CrewGrids(lobby).Contains(grid)).ToArray())
        {
            if (KeepsClaim(lobby, grid, actor.PlayerSession.UserId))
                continue;

            _ships.ReleaseShip(lobby.Id, grid);
            _shipHealth.Remove(lobby.Id);
            if (TryComp<WGShipAccessComponent>(grid, out var access) && access.CrewId == lobby.Id)
            {
                SyncCrewShip((grid, access), null);
                if (access.Mode == WGShipAccessMode.Crew)
                    _shipAccess.SetMode((grid, access), WGShipAccessMode.Private);
            }

            NotifyCrew(lobby, Loc.GetString("wg-round-setup-ship-unassigned", ("ship", Name(grid))));
        }
    }

    /// <summary>Lists crew-held deeds with reasons for unavailable ships, using character names only.</summary>
    private WGRoundSetupShipChoice[] CrewShipChoices(Lobby lobby)
    {
        var ships = new List<WGRoundSetupShipChoice>();
        foreach (var (user, member) in lobby.Members)
        {
            if (!_players.TryGetSessionById(user, out var owner))
                continue;
            var allowed = TryAssignedShip(lobby, owner, out var grid, out var reason);
            if (_ships.SnapshotShip(grid) is { } ship)
                ships.Add(new WGRoundSetupShipChoice(user, member.Name, ship, allowed ? null : Loc.GetString(reason)));
        }
        return ships.ToArray();
    }

    private bool ValidShipChange(Lobby lobby, ShipChange pending) => pending.Host == lobby.Host &&
        _players.TryGetSessionById(pending.Owner, out var owner) && TryAssignedShip(lobby, owner, out var grid, out _) && grid == pending.Ship;

    private WGRoundSetupShipChoice? PendingShipFor(Lobby lobby, NetUserId user) =>
        lobby.PendingShip is { } pending && (user == lobby.Host || user == pending.Owner) && ValidShipChange(lobby, pending) &&
        _ships.SnapshotShip(pending.Ship) is { } ship
            ? new WGRoundSetupShipChoice(pending.Owner, lobby.Members[pending.Owner].Name, ship, RequestId: pending.Id) : null;

    /// <summary>The leader selects a current member's deed; only its holder may approve someone else's request.</summary>
    private bool RequestCrewShip(Lobby lobby, ICommonSession session, NetUserId? ownerId, NetEntity? requested, out string error)
    {
        error = "wg-round-setup-assign-ship-leader";
        if (session.UserId != lobby.Host || !lobby.Started || !lobby.Members[session.UserId].Spawned)
            return false;
        error = "wg-round-setup-assign-ship-deed";
        if (ownerId == null || !_players.TryGetSessionById(ownerId.Value, out var owner) ||
            !TryAssignedShip(lobby, owner, out var grid, out error))
            return false;
        error = "wg-round-setup-assign-ship-changed";
        if (requested != GetNetEntity(grid))
            return false;
        if (owner.UserId == session.UserId)
            return CompleteShipChange(lobby, owner, grid, out error);
        lobby.PendingShip = new ShipChange(++_nextShipChangeId, session.UserId, owner.UserId, grid);
        _crewChat.DispatchServerMessage(owner, Loc.GetString("wg-round-setup-assign-ship-requested",
            ("leader", lobby.Members[lobby.Host].Name), ("ship", Name(grid))));
        SendState(owner);
        return true;
    }

    /// <summary>Approval is tied to both the requesting leader and the owner's current deed.</summary>
    private bool ApproveCrewShip(Lobby lobby, ICommonSession owner, NetEntity? requested, int requestId, out string error)
    {
        error = "wg-round-setup-assign-ship-changed";
        if (lobby.PendingShip is not { } pending || pending.Owner != owner.UserId || pending.Id != requestId ||
            !ValidShipChange(lobby, pending) || requested != GetNetEntity(pending.Ship))
            return false;
        return CompleteShipChange(lobby, owner, pending.Ship, out error);
    }

    /// <summary>Switches spawning, automatic access and announcements only after the owner has consented.</summary>
    private bool CompleteShipChange(Lobby lobby, ICommonSession owner, EntityUid grid, out string error)
    {
        var previous = CrewGrids(lobby).ToArray();
        var claims = ShipClaims(lobby, grid).ToArray();
        error = "wg-round-setup-assign-ship-gone";
        if (!_ships.AssignShip(lobby.Id, grid))
            return false;
        // The deed holder took the ship with them when they left these crews.
        foreach (var other in claims)
        {
            _ships.ReleaseShip(other.Id, grid);
            _shipHealth.Remove(other.Id);
            NotifyCrew(other, Loc.GetString("wg-round-setup-ship-taken", ("ship", Name(grid))));
        }
        foreach (var old in previous)
        {
            if (TerminatingOrDeleted(old) || !TryComp<WGShipAccessComponent>(old, out var oldAccess) || oldAccess.CrewId != lobby.Id)
                continue;
            SyncCrewShip((old, oldAccess), null);
            if (oldAccess.Mode == WGShipAccessMode.Crew)
                _shipAccess.SetMode((old, oldAccess), WGShipAccessMode.Private);
        }
        var ship = TryComp<WGShipAccessComponent>(grid, out var currentAccess)
            ? new Entity<WGShipAccessComponent>(grid, currentAccess) : _shipAccess.SetupShip(grid, owner.AttachedEntity);
        CaptureCrewCard(lobby.Members[owner.UserId], owner);
        SyncCrewShip(ship, lobby);
        lobby.PendingShip = null;
        _shipAccess.SetMode(ship, WGShipAccessMode.Crew);
        NotifyCrew(lobby, Loc.GetString("wg-round-setup-ship-changed", ("ship", Name(grid))));
        return true;
    }
}
