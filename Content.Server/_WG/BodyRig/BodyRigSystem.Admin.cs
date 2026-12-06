using System.Linq;
using System.Threading.Tasks;
using Content.Server.Chat.Managers;
using Content.Shared._WG.BodyRig;
using Content.Shared.Database;
using Robust.Shared.Network;

namespace Content.Server._WG.BodyRig;

// What admins do to the shared library: what BodyRigAdminEui goes through.
public sealed partial class BodyRigSystem
{
    [Dependency] private IChatManager _chat = default!;

    public void LogAdminError(Exception e)
    {
        Log.Error($"Changing the shared custom bodies threw: {e}");
    }

    /// <summary>A page of the admin library and one row more if there are any, or null when it can't be read.</summary>
    public async Task<List<BodyRigAdminRow>?> GetAdminRows(BodyRigAdminFilter filter, bool part, string search, int page)
    {
        try
        {
            return await Retry(() => _db.GetBodyRigAdminRowsAsync(filter, part, search, page * SharedPage, SharedPage + 1));
        }
        catch (Exception e)
        {
            Log.Error($"Reading the custom bodies for an admin threw: {e}");
            return null;
        }
    }

    /// <summary>The encoded body for a hash, blocked or not.</summary>
    public async Task<byte[]?> GetAnyData(string hash)
    {
        try
        {
            return await _db.GetAnyBodyRigDataAsync(hash);
        }
        catch (Exception e)
        {
            Log.Error($"Reading custom body {hash} threw: {e}");
            return null;
        }
    }

    /// <summary>
    /// Takes a body or part out of the shared library, or lets it be shared again. Players keep what they have of it.
    /// Returns false when the server has none with this hash.
    /// </summary>
    public async Task<bool> SetUnlisted(string hash, bool unlisted, string actor)
    {
        if (!BodyRigRules.IsValidHash(hash) || await _db.SetBodyRigUnlistedAsync(hash, unlisted) is not { } owners)
            return false;

        _adminLog.Add(LogType.Identity, LogImpact.Medium,
            $"{actor} {(unlisted ? "took custom body" : "let custom body")} {hash} {(unlisted ? "out of the shared library" : "be shared again")}");
        await SendLibraries(owners);
        return true;
    }

    /// <summary>Lets a player share nothing and stops sharing what they do, or lets them share again.</summary>
    public async Task<bool> SetSharingBan(Guid player, bool banned, string actor)
    {
        if (!await _db.SetBodyRigSharingBanAsync(player, banned, actor))
            return false;

        _adminLog.Add(LogType.Identity, LogImpact.Medium,
            $"{actor} {(banned ? "banned" : "unbanned")} {player} {(banned ? "from" : "for")} sharing custom bodies");
        await SendLibraries(new List<Guid> { player });
        return true;
    }

    /// <summary>Sends players who are here their libraries, as what is shared in them changed.</summary>
    private async Task SendLibraries(List<Guid> players)
    {
        foreach (var player in players.Distinct())
        {
            if (_player.TryGetSessionById(new NetUserId(player), out var session))
                await SendLibrary(session);
        }
    }
}
