using Robust.Shared.Network;

namespace Content.Server.Administration.Managers;

public sealed partial class BanManager
{
    /// <summary>
    /// Whether a connected player has a role ban in force, read from the connect-time cache but checked against its
    /// end, which the cache itself only drops at round restart. False when the player isn't connected.
    /// </summary>
    public bool HasRoleBanInForce(NetUserId playerUserId, string role)
    {
        if (!_playerManager.TryGetSessionById(playerUserId, out var session)
            || !_cachedRoleBans.TryGetValue(session, out var roleBans))
        {
            return false;
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var ban in roleBans)
        {
            if (ban.Role == role && (ban.ExpirationTime == null || ban.ExpirationTime > now))
                return true;
        }

        return false;
    }
}
