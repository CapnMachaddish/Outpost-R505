using System.Linq;
using Content.Server._WG.RoundSetup;
using Content.Shared._WG.QuickSignals;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Ghost;
using Robust.Shared.Player;

namespace Content.Server._WG.QuickSignals;

/// <summary>Keeps signals bearable in a crowd: each reaches the nearest few strangers, and the sender's whole crew.</summary>
public sealed partial class WGQuickSignalSystem
{
    [Dependency] private WGRoundSetupSystem _roundSetup = default!;
    [Dependency] private WGShipAccessSystem _shipAccess = default!;

    private void OnCrewRequest(WGQuickSignalCrewRequestEvent msg, EntitySessionEventArgs args)
    {
        var inCrew = args.SenderSession.AttachedEntity is { } body && InCrew(body);
        RaiseNetworkEvent(new WGQuickSignalCrewEvent { InCrew = inCrew }, args.SenderSession);
    }

    /// <summary>
    /// Which of those who would hear a signal are sent it, and whether each is the sender's crew: the nearest few
    /// strangers, every crewmate and every ghost. A crew-only signal goes to no strangers.
    /// </summary>
    public List<(EntityUid Body, bool Crew)> Reached(EntityUid sender, WGQuickSignalPrototype signal, List<EntityUid> heard, bool crewOnly = false)
    {
        var reach = _cfg.GetCVar(signal.Urgent ? WGQuickSignalCVars.UrgentReach : WGQuickSignalCVars.Reach);
        var from = _transform.GetWorldPosition(sender);

        var byDistance = new List<(EntityUid Body, float Distance)>(heard.Count);
        foreach (var body in heard)
        {
            byDistance.Add((body, (_transform.GetWorldPosition(body) - from).LengthSquared()));
        }

        byDistance.Sort((a, b) => a.Distance.CompareTo(b.Distance));

        var crew = CrewOf(sender, heard);
        var reached = new List<(EntityUid, bool)>();
        var strangers = 0;
        foreach (var (body, _) in byDistance)
        {
            var mate = crew.Contains(body);
            if (!mate && !HasComp<GhostComponent>(body) && (crewOnly || reach > 0 && ++strangers > reach))
                continue;

            reached.Add((body, mate));
        }

        return reached;
    }

    /// <summary>Which of these bodies are in the sender's Crew Setup crew, or are crew of a ship the sender is crew of.</summary>
    private HashSet<EntityUid> CrewOf(EntityUid sender, List<EntityUid> bodies)
    {
        var crew = new HashSet<EntityUid>(SetupCrew(sender));

        var ships = EntityQueryEnumerator<WGShipAccessComponent>();
        while (ships.MoveNext(out var grid, out var ship))
        {
            if (!IsShipCrew(sender, (grid, ship)))
                continue;

            foreach (var body in bodies)
            {
                if (!crew.Contains(body) && IsShipCrew(body, (grid, ship)))
                    crew.Add(body);
            }
        }

        return crew;
    }

    /// <summary>Whether a body has a crew to signal: crewmates from Crew Setup, or a ship with more than its owner to it.</summary>
    public bool InCrew(EntityUid body)
    {
        if (SetupCrew(body).Count > 1)
            return true;

        var ships = EntityQueryEnumerator<WGShipAccessComponent>();
        while (ships.MoveNext(out var grid, out var ship))
        {
            if ((ship.CrewKeys.Count > 0 || ship.AllowList.Count > 0) && IsShipCrew(body, (grid, ship)))
                return true;
        }

        return false;
    }

    /// <summary>The bodies of a body's Crew Setup crew, its own among them; empty for one its player only borrows.</summary>
    private List<EntityUid> SetupCrew(EntityUid body)
    {
        if (!TryComp<ActorComponent>(body, out var actor))
            return new List<EntityUid>();

        var crew = _roundSetup.CrewInRound(actor.PlayerSession.UserId).Select(member => member.Body).ToList();
        return crew.Contains(body) ? crew : new List<EntityUid>();
    }

    /// <summary>The ship's owner, its linked crew and the cards on its allow list. A linked company or faction is too wide.</summary>
    private bool IsShipCrew(EntityUid body, Entity<WGShipAccessComponent> ship)
    {
        if (_shipAccess.IsOwner(body, ship))
            return true;

        return _shipAccess.TryGetCard(body, out var card) && _shipAccess.TryGetKey(card, out var key) &&
               (ship.Comp.CrewKeys.Contains(key) || _shipAccess.TryGetEntry(ship.Comp, key, out _));
    }
}
