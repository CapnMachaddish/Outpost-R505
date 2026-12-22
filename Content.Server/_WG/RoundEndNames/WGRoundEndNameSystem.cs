using System.Linq;
using Content.Server.Administration.Managers;
using Content.Shared._WG.RoundEndNames;
using Content.Shared.GameTicking;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RoundEndNames;

/// <summary>
/// Takes the account names of players who asked for it (<see cref="WGRoundEndNameCVars.HideName"/>) out of everything
/// sent at round end. Only active admins are sent the full list.
/// </summary>
public sealed partial class WGRoundEndNameSystem : EntitySystem
{
    /// <summary>How often the choices of connected players are noted, for those who leave before the round ends.</summary>
    private static readonly TimeSpan NoteInterval = TimeSpan.FromSeconds(5);

    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetConfigurationManager _netCfg = default!;
    [Dependency] private IPlayerManager _players = default!;

    /// <summary>Players whose name was to be hidden when last noted. A client's cvars are gone once it disconnects.</summary>
    private readonly HashSet<NetUserId> _hidden = new();

    private TimeSpan _nextNote;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.RealTime < _nextNote)
            return;

        _nextNote = _timing.RealTime + NoteInterval;
        NoteChoices();
    }

    /// <summary>Notes what every connected player has chosen.</summary>
    public void NoteChoices()
    {
        foreach (var session in _players.Sessions)
        {
            // Its settings may not have arrived before then.
            if (session.Status != SessionStatus.InGame)
                continue;

            if (HasChosen(session))
                _hidden.Add(session.UserId);
            else
                _hidden.Remove(session.UserId);
        }
    }

    /// <summary>Whether a player's account name is left out at round end, by their setting now or when they left.</summary>
    public bool Hides(NetUserId user) =>
        _players.TryGetSessionById(user, out var session) && session.Status == SessionStatus.InGame
            ? HasChosen(session)
            : _hidden.Contains(user);

    /// <summary>The name to show for a player at round end: their account name, or a stand-in if they hide it.</summary>
    public string Shown(NetUserId user, string name) => Hides(user) ? Loc.GetString("wg-round-end-name-hidden") : name;

    /// <summary>
    /// The list as other players may see it. Hidden names are sorted by character, since their place in a list sorted by
    /// account name would hint at them. <paramref name="keepIds"/> leaves the account IDs in, for the server's own use.
    /// </summary>
    public RoundEndMessageEvent.RoundEndPlayerInfo[] Public(RoundEndMessageEvent.RoundEndPlayerInfo[] players, bool keepIds = false)
    {
        var shown = new List<RoundEndMessageEvent.RoundEndPlayerInfo>(players.Length);
        foreach (var player in players)
        {
            var info = player;
            if (info.PlayerGuid is { } user && Hides(user))
            {
                var stand = Loc.GetString("wg-round-end-name-hidden");
                // An admin ghost with no character goes by the account name.
                if (info.PlayerICName == info.PlayerOOCName)
                    info.PlayerICName = stand;

                info.PlayerOOCName = stand;
                if (!keepIds)
                    info.PlayerGuid = null;
            }

            shown.Add(info);
        }

        return shown.OrderBy(info => info.PlayerOOCName).ThenBy(info => info.PlayerICName).ToArray();
    }

    /// <summary>Sends the summary: with every name to active admins, and as others may see it to everyone else and the replay.</summary>
    public void Send(RoundEndMessageEvent full, RoundEndMessageEvent.RoundEndPlayerInfo[] shown)
    {
        var message = new RoundEndMessageEvent(full.GamemodeTitle, full.RoundEndText, full.RoundDuration, full.RoundId,
            full.PlayerCount, shown, full.RestartSound);
        RaiseNetworkEvent(full, Filter.Empty().AddWhere(session => _admins.IsAdmin(session)), recordReplay: false);
        RaiseNetworkEvent(message, Filter.Broadcast().RemoveWhere(session => _admins.IsAdmin(session)));
    }

    /// <summary>A client's setting. A client can send a value of the wrong type for it, which counts as not set.</summary>
    private bool HasChosen(ICommonSession session)
    {
        try
        {
            return _netCfg.GetClientCVar(session.Channel, WGRoundEndNameCVars.HideName);
        }
        catch (InvalidCastException)
        {
            return false;
        }
    }
}
