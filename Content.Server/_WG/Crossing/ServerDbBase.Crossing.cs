using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.SideServer;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

/// <summary>Whether people can go over to the other server now, and where it is.</summary>
public readonly record struct WGOtherSide(bool Up, int Players, int Cap, int Coming, string? Address)
{
    /// <summary>Those on their way count as being there.</summary>
    public bool HasRoom => Up && Players + Coming < Cap;
}

/// <summary>How a journey to this server ended.</summary>
public enum WGJourneyEnd : byte
{
    /// <summary>A file of this server has them.</summary>
    InFile,

    /// <summary>They died or were deleted before one did.</summary>
    NoMore,

    /// <summary>The round ended and no file could be written. They are unpacked again.</summary>
    Again,
}

// People who walk from one server to the other.
public abstract partial class ServerDbBase
{
    /// <summary>How long somebody on their way keeps their place on the other server.</summary>
    private const int WGPlaceKeptMinutes = 2;

    /// <summary>Tells the other server how full this one is and where it is.</summary>
    public async Task WGSetRoom(int players, int cap, string? address, CancellationToken cancel = default)
    {
        if (WGSide is not { } side)
            return;

        await using var db = await GetDb(cancel);
        var instance = side.Instance;
        await db.DbContext.WolfgateSideServer.Where(s => s.Instance == instance)
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.Players, players)
                .SetProperty(s => s.Cap, cap)
                .SetProperty(s => s.Address, address), cancel);
    }

    /// <summary>How the other server is doing.</summary>
    public async Task<WGOtherSide> WGLookOver(CancellationToken cancel = default)
    {
        if (WGSide is not { } side)
            return default;

        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var other = (int) (side.IsSide ? WGSideRole.Main : WGSideRole.Side);
        var there = await ctx.WolfgateSideServer.AsNoTracking()
            .Where(s => s.Role == other && s.AliveUntil > DateTime.UtcNow)
            .Select(s => new { s.Players, s.Cap, s.Address })
            .FirstOrDefaultAsync(cancel);
        if (there == null)
            return default;

        var coming = await ctx.WolfgateCrossing
            .CountAsync(c => c.ToRole == other && c.ArrivedAt == null && c.LeftAt > DateTime.UtcNow.AddMinutes(-WGPlaceKeptMinutes), cancel);
        return new WGOtherSide(true, there.Players, there.Cap, coming, there.Address);
    }

    /// <summary>
    /// Writes down that somebody leaves for the other server. False if this server doesn't hold their account, and then
    /// nothing is written. Once this is true their body may not be anywhere on this server any more.
    /// </summary>
    public async Task<bool> WGLeaveFor(WolfgateCrossing crossing, CancellationToken cancel = default)
    {
        var side = WGSide ?? throw new InvalidOperationException("This server shares its database with nobody.");
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        await using var tx = await ctx.Database.BeginTransactionAsync(cancel);
        var (user, server, instance, id) = (crossing.UserId, side.ServerId, side.Instance, crossing.Id);

        // A write and not a look, so that the other server can't take the account before this is done.
        if (await ctx.WolfgateAccountLease.Where(l => l.UserId == user && l.Instance == instance)
                .ExecuteUpdateAsync(set => set.SetProperty(l => l.ServerId, server), cancel) != 1)
            return false;

        // Nobody is on their way twice. What is still open of a journey to here ended with this one.
        if (await ctx.WolfgateCrossing.AnyAsync(c => c.UserId == user && c.ArrivedAt == null, cancel))
            return false;
        await ctx.WolfgateCrossing.Where(c => c.UserId == user && c.SettledAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.SettledAt, c => DateTime.UtcNow), cancel);

        crossing.LeftAt = DateTime.UtcNow;
        crossing.FromServerId = side.ServerId;
        crossing.ToRole = (int) (side.IsSide ? WGSideRole.Main : WGSideRole.Side);
        ctx.WolfgateCrossing.Add(crossing);
        await ctx.SaveChangesAsync(cancel);
        await ctx.WolfgateCrossing.Where(c => c.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.LeftAt, c => DateTime.UtcNow), cancel);
        await tx.CommitAsync(cancel);
        return true;
    }

    /// <summary>Whether a journey is on the record, whatever has become of it since.</summary>
    public async Task<bool> WGHasLeft(Guid crossing, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgateCrossing.AnyAsync(c => c.Id == crossing, cancel);
    }

    /// <summary>
    /// Somebody who is on their way to this server, who never got to the other one and is back, or who had arrived on a run
    /// of this one that ended before they were in any file. Null if there is no such thing.
    /// </summary>
    public async Task<WolfgateCrossing?> WGFindArrival(NetUserId user, CancellationToken cancel = default)
    {
        if (WGSide is not { } side)
            return null;

        await using var db = await GetDb(cancel);
        var (id, server, role, instance) = (user.UserId, side.ServerId, (int) side.Role, side.Instance);
        var found = await db.DbContext.WolfgateCrossing.AsNoTracking()
            .Where(c => c.UserId == id && (c.ToRole == role || c.FromServerId == server) && c.SettledAt == null
                        && (c.ArrivedAt == null || c.ArrivedServerId == server && c.ArrivedInstance != instance))
            .OrderByDescending(c => c.LeftAt)
            .FirstOrDefaultAsync(cancel);
        if (found != null)
            found.LeftAt = NormalizeDatabaseTime(found.LeftAt);
        return found;
    }

    /// <summary>
    /// Notes that somebody has been unpacked here. False if another run has done that since, and then the body that was
    /// unpacked is one too many. Asked again by the same run, the answer is the same.
    /// </summary>
    /// <param name="settled">Whether nothing more has to be kept of them, as on a server whose rounds end.</param>
    public async Task<bool> WGArrive(Guid crossing, bool settled, CancellationToken cancel = default)
    {
        var side = WGSide ?? throw new InvalidOperationException("This server shares its database with nobody.");
        await using var db = await GetDb(cancel);
        var (server, instance) = (side.ServerId, side.Instance);
        if (await db.DbContext.WolfgateCrossing
            .Where(c => c.Id == crossing && c.SettledAt == null
                        && (c.ArrivedAt == null || c.ArrivedServerId == server && c.ArrivedInstance != instance))
            .ExecuteUpdateAsync(set => set
                .SetProperty(c => c.ArrivedAt, c => DateTime.UtcNow)
                .SetProperty(c => c.ArrivedServerId, server)
                .SetProperty(c => c.ArrivedInstance, instance)
                .SetProperty(c => c.SettledAt, c => settled ? (DateTime?) DateTime.UtcNow : null), cancel) == 1)
            return true;

        return await db.DbContext.WolfgateCrossing
            .AnyAsync(c => c.Id == crossing && c.ArrivedServerId == server && c.ArrivedInstance == instance, cancel);
    }

    /// <summary>
    /// Notes how journeys ended that led to this run. Nobody is unpacked from the record again, unless the round ended before
    /// a file had them.
    /// </summary>
    public async Task WGSettle(IReadOnlyDictionary<Guid, WGJourneyEnd> journeys, CancellationToken cancel = default)
    {
        if (WGSide is not { } side || journeys.Count == 0)
            return;

        await using var db = await GetDb(cancel);
        var instance = side.Instance;
        foreach (var ended in journeys.GroupBy(pair => pair.Value, pair => pair.Key))
        {
            var (inFile, over, ids) = (ended.Key == WGJourneyEnd.InFile, ended.Key != WGJourneyEnd.Again, ended.ToList());
            await db.DbContext.WolfgateCrossing
                .Where(c => ids.Contains(c.Id) && c.ArrivedInstance == instance && c.SettledAt == null)
                .ExecuteUpdateAsync(set => set
                    .SetProperty(c => c.SettledAt, c => over ? (DateTime?) DateTime.UtcNow : null)
                    .SetProperty(c => c.ArrivedInstance, c => inFile ? c.ArrivedInstance : null), cancel);
        }
    }
    /// <summary>
    /// The bodies that are in no file of this server that counts for them, whatever the files say. The last journey of each
    /// tells: it led away from here, or they arrived and were not saved since, or they are no more.
    /// </summary>
    public async Task<HashSet<Guid>> WGInNoFile(CancellationToken cancel = default)
    {
        if (WGSide is not { } side)
            return new();

        await using var db = await GetDb(cancel);
        var id = side.ServerId;
        var journeys = await db.DbContext.WolfgateCrossing.AsNoTracking()
            .Select(c => new { c.Body, c.LeftAt, InFile = c.ArrivedServerId == id && c.SettledAt != null && c.ArrivedInstance != null })
            .ToListAsync(cancel);
        return journeys.GroupBy(c => c.Body).Where(body => !body.MaxBy(c => c.LeftAt)!.InFile).Select(body => body.Key).ToHashSet();
    }
}
