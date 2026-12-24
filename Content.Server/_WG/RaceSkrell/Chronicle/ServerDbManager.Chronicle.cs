using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.RaceSkrell.Chronicle;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>A character's chronicle, newest page first.</summary>
    Task<List<WolfgateChronicleEntry>> GetChronicleAsync(int profileId, CancellationToken cancel = default);

    /// <summary>The chronicles of all of a player's characters, newest page first, for staff.</summary>
    Task<List<WGStaffChroniclePage>> GetPlayerChroniclesAsync(Guid userId, CancellationToken cancel = default);

    /// <summary>
    /// Adds a page and lets the oldest fall out past <paramref name="keep"/>. Returns its id, or null when the character
    /// already has a page for that round.
    /// </summary>
    Task<int?> AddChronicleEntryAsync(WolfgateChronicleEntry entry, int keep, CancellationToken cancel = default);

    /// <summary>Replaces the signatures under a page. False when the page is gone.</summary>
    Task<bool> SetChronicleSignaturesAsync(int id, string signatures, CancellationToken cancel = default);

    /// <summary>Deletes a page and returns it, or null when there is none.</summary>
    Task<WolfgateChronicleEntry?> DeleteChronicleEntryAsync(int id, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<List<WolfgateChronicleEntry>> GetChronicleAsync(int profileId, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetChronicleAsync(profileId, cancel));
    }

    public Task<List<WGStaffChroniclePage>> GetPlayerChroniclesAsync(Guid userId, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPlayerChroniclesAsync(userId, cancel));
    }

    public Task<int?> AddChronicleEntryAsync(WolfgateChronicleEntry entry, int keep, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddChronicleEntryAsync(entry, keep, cancel));
    }

    public Task<bool> SetChronicleSignaturesAsync(int id, string signatures, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetChronicleSignaturesAsync(id, signatures, cancel));
    }

    public Task<WolfgateChronicleEntry?> DeleteChronicleEntryAsync(int id, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DeleteChronicleEntryAsync(id, cancel));
    }
}
