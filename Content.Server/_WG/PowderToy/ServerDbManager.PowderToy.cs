using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

/// <summary>A gallery creation without its save or thumbnail.</summary>
public sealed record WolfgatePowderCreationInfo(
    int Id,
    Guid Author,
    string AuthorName,
    string Title,
    string Description,
    string Hash,
    int Particles,
    DateTime CreatedAt,
    bool Removed,
    int Likes);

public partial interface IServerDbManager
{
    /// <summary>Every creation, removed ones included, without saves and thumbnails.</summary>
    Task<List<WolfgatePowderCreationInfo>> GetPowderCreationsAsync(CancellationToken cancel = default);

    Task<byte[]?> GetPowderSaveAsync(int id, CancellationToken cancel = default);

    Task<byte[]?> GetPowderThumbnailAsync(int id, CancellationToken cancel = default);

    /// <summary>Adds a creation and returns its id, or null when the same save is already stored.</summary>
    Task<int?> AddPowderCreationAsync(WolfgatePowderCreation creation, CancellationToken cancel = default);

    /// <summary>Deletes a creation and its +1s.</summary>
    Task DeletePowderCreationAsync(int id, CancellationToken cancel = default);

    /// <summary>Hides a creation from the gallery, or puts it back. False when there is no such creation.</summary>
    Task<bool> SetPowderCreationRemovedAsync(int id, bool removed, CancellationToken cancel = default);

    /// <summary>The creations a player gave a +1.</summary>
    Task<List<int>> GetPowderLikesAsync(Guid userId, CancellationToken cancel = default);

    /// <summary>Gives or takes back a player's +1. False when it already was that way.</summary>
    Task<bool> SetPowderLikeAsync(int id, Guid userId, bool liked, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<List<WolfgatePowderCreationInfo>> GetPowderCreationsAsync(CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPowderCreationsAsync(cancel));
    }

    public Task<byte[]?> GetPowderSaveAsync(int id, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPowderSaveAsync(id, cancel));
    }

    public Task<byte[]?> GetPowderThumbnailAsync(int id, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPowderThumbnailAsync(id, cancel));
    }

    public Task<int?> AddPowderCreationAsync(WolfgatePowderCreation creation, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddPowderCreationAsync(creation, cancel));
    }

    public Task DeletePowderCreationAsync(int id, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DeletePowderCreationAsync(id, cancel));
    }

    public Task<bool> SetPowderCreationRemovedAsync(int id, bool removed, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetPowderCreationRemovedAsync(id, removed, cancel));
    }

    public Task<List<int>> GetPowderLikesAsync(Guid userId, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPowderLikesAsync(userId, cancel));
    }

    public Task<bool> SetPowderLikeAsync(int id, Guid userId, bool liked, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetPowderLikeAsync(id, userId, liked, cancel));
    }
}

public abstract partial class ServerDbBase
{
    public async Task<List<WolfgatePowderCreationInfo>> GetPowderCreationsAsync(CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgatePowderCreation.AsNoTracking()
            .Select(c => new WolfgatePowderCreationInfo(c.Id, c.AuthorUserId, c.AuthorName, c.Title, c.Description, c.Hash,
                c.Particles, c.CreatedAt, c.Removed, c.Likes.Count))
            .ToListAsync(cancel);
    }

    public async Task<byte[]?> GetPowderSaveAsync(int id, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgatePowderCreation.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => c.Save)
            .SingleOrDefaultAsync(cancel);
    }

    public async Task<byte[]?> GetPowderThumbnailAsync(int id, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgatePowderCreation.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => c.Thumbnail)
            .SingleOrDefaultAsync(cancel);
    }

    public async Task<int?> AddPowderCreationAsync(WolfgatePowderCreation creation, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        if (await ctx.WolfgatePowderCreation.AnyAsync(c => c.Hash == creation.Hash, cancel))
            return null;

        ctx.WolfgatePowderCreation.Add(creation);
        await ctx.SaveChangesAsync(cancel);
        return creation.Id;
    }

    public async Task DeletePowderCreationAsync(int id, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        await db.DbContext.WolfgatePowderCreation.Where(c => c.Id == id).ExecuteDeleteAsync(cancel);
    }

    public async Task<bool> SetPowderCreationRemovedAsync(int id, bool removed, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var changed = await db.DbContext.WolfgatePowderCreation
            .Where(c => c.Id == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.Removed, removed), cancel);
        return changed > 0;
    }

    public async Task<List<int>> GetPowderLikesAsync(Guid userId, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgatePowderLike.AsNoTracking()
            .Where(l => l.UserId == userId)
            .Select(l => l.CreationId)
            .ToListAsync(cancel);
    }

    public async Task<bool> SetPowderLikeAsync(int id, Guid userId, bool liked, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var given = ctx.WolfgatePowderLike.Where(l => l.CreationId == id && l.UserId == userId);
        if (!liked)
            return await given.ExecuteDeleteAsync(cancel) > 0;

        if (await given.AnyAsync(cancel))
            return false;

        ctx.WolfgatePowderLike.Add(new WolfgatePowderLike { CreationId = id, UserId = userId });
        await ctx.SaveChangesAsync(cancel);
        return true;
    }
}
