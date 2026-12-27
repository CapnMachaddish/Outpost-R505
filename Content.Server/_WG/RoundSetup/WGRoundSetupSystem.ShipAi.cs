using System.Linq;
using Content.Server._WG.Cyborgs;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.RoundSetup;
using Content.Shared._WG.ShipAi;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.RoundSetup;

/// <summary>Crews led by their ship's AI, and crews that look for one.</summary>
public sealed partial class WGRoundSetupSystem
{
    [Dependency] private WGAiCoreGhostRoleSystem _aiCores = default!;

    /// <summary>The jobs a member may pick for themselves: only the leader can be the ship's AI without an opening.</summary>
    private static WGRoundSetupJob[] OwnJobs(Lobby lobby, NetUserId user, List<WGRoundSetupJob> jobs) =>
        jobs.Where(job => job.Id != WGShipAiRules.Job || lobby.Host == user).ToArray();

    /// <summary>
    /// Settles what a change of leader, job or ship leaves behind: a former leader gives up the AI job, and a ship the
    /// leader can no longer buy in their job is dropped. Then it closes the AI openings no core is left for and keeps the
    /// cores of the others from ghosts. Every way a core is let go of ends here: the opening removed or filled, the crew
    /// gone, or its ship changed. True when anything changed.
    /// </summary>
    private bool SyncShipAi()
    {
        var changed = false;
        var kept = new HashSet<EntityUid>();
        foreach (var lobby in _lobbies.Values)
        {
            foreach (var (user, member) in lobby.Members)
            {
                if (user == lobby.Host || member.Spawned || member.RoleId != null || member.Job != WGShipAiRules.Job)
                    continue;

                member.Job = null;
                member.Station = null;
                UnreadyMember(user, member);
                changed = true;
            }

            changed |= DropCorelessShip(lobby);
            changed |= SyncAiOpening(lobby, kept);
        }

        _aiCores.Reserve(kept);
        return changed;
    }

    /// <summary>Whether the leader can add an opening for an AI: their ship has a core nobody has played, and they aren't its AI.</summary>
    private bool CanOfferAi(Lobby lobby) =>
        lobby.Scenario == WGRoundScenario.Ship && lobby.Members[lobby.Host].Job != WGShipAiRules.Job &&
        lobby.Roles.Values.All(role => role.Job != WGShipAiRules.Job) && HasFreeCore(lobby, out _);

    /// <summary>Whether the crew's ship has a core for an AI: by its design before the launch, by looking aboard after it.</summary>
    private bool HasFreeCore(Lobby lobby, out EntityUid brain)
    {
        brain = default;
        return lobby.Started
            ? _ships.TryGetFreeCore(lobby.Id, out _, out brain)
            : lobby.Vessel != null && _prototypes.TryIndex<VesselPrototype>(lobby.Vessel, out var vessel) && WGShipAiRules.HasCore(vessel);
    }

    /// <summary>Closes a crew's AI opening when there is no core for it, and otherwise notes the core to keep.</summary>
    private bool SyncAiOpening(Lobby lobby, HashSet<EntityUid> kept)
    {
        var openings = lobby.Roles.Values.Where(role => role.Job == WGShipAiRules.Job).ToArray();
        if (openings.Length == 0)
            return false;

        var changed = false;
        foreach (var extra in openings.Skip(1))
        {
            CloseAiOpening(lobby, extra);
            changed = true;
        }

        var opening = openings[0];
        opening.Capacity = 1;
        if (lobby.Members.Values.Any(member => member.RoleId == opening.Id && member.Spawned))
            return changed;

        var host = lobby.Members[lobby.Host];
        var brain = EntityUid.Invalid;
        if (lobby.Scenario != WGRoundScenario.Ship || host.Job == WGShipAiRules.Job && host.RoleId != opening.Id || !HasFreeCore(lobby, out brain))
        {
            CloseAiOpening(lobby, opening);
            return true;
        }

        if (lobby.Started)
            kept.Add(brain);
        return changed;
    }

    /// <summary>Takes an AI opening away, from whoever had it and hasn't spawned too, and tells them.</summary>
    private void CloseAiOpening(Lobby lobby, LobbyRole opening)
    {
        foreach (var (user, member) in lobby.Members)
        {
            if (member.RoleId != opening.Id || member.Spawned)
                continue;

            member.RoleId = null;
            member.Job = null;
            member.Station = null;
            UnreadyMember(user, member);
            if (_players.TryGetSessionById(user, out var session))
                _crewChat.DispatchServerMessage(session, Loc.GetString("wg-round-setup-ai-opening-closed"));
        }

        foreach (var request in lobby.Requests.Where(request => request.Value == opening.Id).Select(request => request.Key).ToArray())
            lobby.Requests.Remove(request);
        lobby.Roles.Remove(opening.Id);
    }

    /// <summary>Clears an unbought ship without a core once the leader means to be its AI.</summary>
    private bool DropCorelessShip(Lobby lobby)
    {
        if (lobby.Started || lobby.HangarLicence != null || lobby.Scenario != WGRoundScenario.Ship || lobby.Vessel == null ||
            lobby.Members[lobby.Host].Job != WGShipAiRules.Job || _ships.IsVesselAvailable(lobby.Vessel, lobby.Faction, WGShipAiRules.Job))
            return false;

        _ships.RemoveScenario(lobby.Id);
        lobby.Vessel = null;
        ResetContributions(lobby);
        return true;
    }
}
