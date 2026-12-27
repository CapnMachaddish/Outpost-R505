using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server.Players.JobWhitelist;

public sealed partial class JobWhitelistManager
{
    /// <summary>The end of the last change asked for, by player. It never fails; it only says that the next one may start.</summary>
    private readonly Dictionary<NetUserId, Task> _wgGlobalChanges = new();

    /// <summary>
    /// Sets the whitelist for every role and waits until it is stored. Changes to one player are made one after another,
    /// in the order they were asked for, and what is remembered here follows what the database has. Whether the database
    /// has it now; an error from the database is thrown.
    /// </summary>
    public async Task<bool> WGSetGlobalWhitelist(NetUserId player, bool on)
    {
        var before = _wgGlobalChanges.GetValueOrDefault(player);
        var done = new TaskCompletionSource();
        _wgGlobalChanges[player] = done.Task;
        try
        {
            if (before != null)
                await before;

            return await WGStoreGlobalWhitelist(player, on);
        }
        finally
        {
            if (_wgGlobalChanges.GetValueOrDefault(player) == done.Task)
                _wgGlobalChanges.Remove(player);

            done.SetResult();
        }
    }

    private async Task<bool> WGStoreGlobalWhitelist(NetUserId player, bool on)
    {
        try
        {
            // The database takes a second entry, or the removal of none, as an error.
            if (await _db.GetWhitelistStatusAsync(player) != on)
            {
                if (on)
                    await _db.AddToWhitelistAsync(player);
                else
                    await _db.RemoveFromWhitelistAsync(player);
            }

            return await WGReadGlobalWhitelist(player) == on;
        }
        catch (Exception)
        {
            // It may be stored all the same.
            try
            {
                await WGReadGlobalWhitelist(player);
            }
            catch (Exception e)
            {
                _log.GetSawmill(nameof(JobWhitelistManager)).Error($"Couldn't read the whitelist of {player} after a change failed: {e}");
            }

            throw;
        }
    }

    /// <summary>Takes over what the database has, and tells the player.</summary>
    private async Task<bool> WGReadGlobalWhitelist(NetUserId player)
    {
        var stored = await _db.GetWhitelistStatusAsync(player);
        if (_globalWhitelists.ContainsKey(player))
            _globalWhitelists[player] = stored;

        if (_player.TryGetSessionById(player, out var session))
            SendWhitelist(session);

        return stored;
    }
}
