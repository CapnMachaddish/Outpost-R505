using System.Linq;
using Content.Shared.Mind;
using Robust.Shared.Network;

namespace Content.Server._WG.RoundSetup;

/// <summary>What the contract board asks of Crew Setup: who is in a player's crew.</summary>
public sealed partial class WGRoundSetupSystem
{
    /// <summary>Every member of a player's crew, them included; just them outside a crew.</summary>
    public IReadOnlyCollection<NetUserId> CrewMembers(NetUserId user) =>
        FindLobby(user) is { } lobby ? lobby.Members.Keys.ToList() : new List<NetUserId> { user };

    /// <summary>The crew's members who are in the round as its members, with their bodies; empty outside a crew.</summary>
    public List<(NetUserId User, EntityUid Body)> CrewInRound(NetUserId user) =>
        FindLobby(user) is { } lobby
            ? lobby.Members.Where(pair => pair.Value is { Spawned: true, Body: not null } && !TerminatingOrDeleted(pair.Value.Body.Value))
                .Select(pair => (pair.Key, pair.Value.Body!.Value))
                .ToList()
            : new List<(NetUserId, EntityUid)>();

    /// <summary>
    /// The crew's members who are in the round as its members, each with the body their character has now. A clone or a
    /// cyborg isn't in the body they joined with, which <see cref="CrewInRound"/> gives. Empty outside a crew.
    /// </summary>
    public List<(NetUserId User, EntityUid Body)> CrewCharacters(NetUserId user)
    {
        var crew = new List<(NetUserId, EntityUid)>();
        if (FindLobby(user) is not { } lobby)
            return crew;

        foreach (var (id, member) in lobby.Members)
        {
            if (!member.Spawned)
                continue;

            var body = TryComp<MindComponent>(member.Mind, out var mind) ? mind.OwnedEntity : member.Body;
            if (body is { } current && !TerminatingOrDeleted(current))
                crew.Add((id, current));
        }

        return crew;
    }

    /// <summary>The id of a player's crew, or null outside a crew.</summary>
    public int? CrewIdOf(NetUserId user) => FindLobby(user)?.Id;

    /// <summary>The crew's name, or null outside a crew.</summary>
    public string? CrewNameOf(NetUserId user) => FindLobby(user) is { } lobby ? CrewName(lobby) : null;
}

/// <summary>A player left their crew by their own choice. Not raised for a kick, a respawn or a disconnect.</summary>
[ByRefEvent]
public readonly record struct WGCrewLeftEvent(NetUserId User, int Crew);
