using System.Diagnostics.CodeAnalysis;
using Content.Shared._WG.RoundSetup;
using Content.Shared.Bed.Sleep;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.RoundSetup;

// What messages to a crew's host need to know about the crew; see Content.Server/_WG/CrewTalk.
public sealed partial class WGRoundSetupSystem
{
    /// <summary>
    /// The host of a crew and its name, if the host is here and waiting in the lobby or playing a conscious character.
    /// </summary>
    public bool TryGetTalkHost(int crew, [NotNullWhen(true)] out ICommonSession? host, out string name)
    {
        host = null;
        name = string.Empty;
        if (!_lobbies.TryGetValue(crew, out var lobby) || !_players.TryGetSessionById(lobby.Host, out host) ||
            !CanTalk(host))
        {
            host = null;
            return false;
        }

        name = CrewName(lobby);
        return true;
    }

    /// <summary>Whether a player could join this crew if its host agreed, and so may ask about it.</summary>
    public bool CanAskCrew(int crew, ICommonSession guest) =>
        _lobbies.TryGetValue(crew, out var lobby) && lobby.Access != WGLobbyAccess.Closed && (!lobby.Started || lobby.AllowLateJoin) &&
        FindLobby(guest.UserId) == null && CanTalk(guest) && CanAdmit(lobby, guest);

    /// <summary>Whether a player is waiting in the lobby or playing a character who could speak: not one who is asleep, down or dead.</summary>
    private bool CanTalk(ICommonSession session) =>
        CanEnter(session) || CanJoinLive(session) &&
        TryComp<MobStateComponent>(session.AttachedEntity, out var state) && state.CurrentState == MobState.Alive &&
        !HasComp<SleepingComponent>(session.AttachedEntity);

    /// <summary>Who leads a crew, whether or not they can talk now; null once the crew is gone.</summary>
    public NetUserId? CrewHost(int crew) => _lobbies.TryGetValue(crew, out var lobby) ? lobby.Host : null;

    /// <summary>Whether a player leads this crew.</summary>
    public bool IsCrewHost(int crew, NetUserId user) => _lobbies.TryGetValue(crew, out var lobby) && lobby.Host == user;

    /// <summary>The character name a player goes by in crew lists.</summary>
    public string TalkName(NetUserId user) =>
        FindLobby(user) is { } lobby ? lobby.Members[user].Name : CharacterName(user);
}
