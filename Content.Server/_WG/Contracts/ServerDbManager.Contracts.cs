using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

/// <summary>A character's stored standing with one contractor, the favours it owes them and the most they have held.</summary>
public sealed record WGStoredContractStanding(string Contractor, int Points, int LastRound, int Favours, int Peak);

/// <summary>How many chapters of one story a character has finished.</summary>
public sealed record WGStoredContractStory(string Story, int Chapters);

public partial interface IServerDbManager
{
    /// <summary>A character's standing with every contractor they have dealt with.</summary>
    Task<List<WGStoredContractStanding>> GetContractStandingAsync(Guid userId, string character, CancellationToken cancel = default);

    /// <summary>Stores a character's standing with one contractor, its favours owed and the most they have held.</summary>
    Task SetContractStandingAsync(Guid userId, string character, string contractor, int points, int round, int favours, int peak,
        CancellationToken cancel = default);

    /// <summary>How far a character is through every story they have started.</summary>
    Task<List<WGStoredContractStory>> GetContractStoriesAsync(Guid userId, string character, CancellationToken cancel = default);

    /// <summary>Stores how many chapters of one story a character has finished.</summary>
    Task SetContractStoryAsync(Guid userId, string character, string story, int chapters, CancellationToken cancel = default);

    /// <summary>Moves a character's standing and stories to a new name, replacing any stale rows there. Returns the rows moved.</summary>
    Task<int> RenameContractCharacterAsync(Guid userId, string from, string to, bool retry = false, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<List<WGStoredContractStanding>> GetContractStandingAsync(Guid userId, string character, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetContractStandingAsync(userId, character, cancel));
    }

    public Task SetContractStandingAsync(Guid userId, string character, string contractor, int points, int round, int favours, int peak,
        CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetContractStandingAsync(userId, character, contractor, points, round, favours, peak, cancel));
    }

    public Task<List<WGStoredContractStory>> GetContractStoriesAsync(Guid userId, string character, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetContractStoriesAsync(userId, character, cancel));
    }

    public Task SetContractStoryAsync(Guid userId, string character, string story, int chapters, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetContractStoryAsync(userId, character, story, chapters, cancel));
    }

    public Task<int> RenameContractCharacterAsync(Guid userId, string from, string to, bool retry = false, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.RenameContractCharacterAsync(userId, from, to, retry, cancel));
    }
}

public abstract partial class ServerDbBase
{
    public async Task<List<WGStoredContractStanding>> GetContractStandingAsync(Guid userId, string character, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgateContractStanding
            .Where(s => s.PlayerUserId == userId && s.CharacterName == character)
            .Select(s => new WGStoredContractStanding(s.Contractor, s.Points, s.LastRound, s.Favours, s.Peak))
            .ToListAsync(cancel);
    }

    public async Task SetContractStandingAsync(Guid userId, string character, string contractor, int points, int round, int favours, int peak,
        CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var entry = await db.DbContext.WolfgateContractStanding
            .SingleOrDefaultAsync(s => s.PlayerUserId == userId && s.CharacterName == character && s.Contractor == contractor, cancel);

        if (entry == null)
        {
            entry = new WolfgateContractStanding { PlayerUserId = userId, CharacterName = character, Contractor = contractor };
            db.DbContext.WolfgateContractStanding.Add(entry);
        }

        entry.Points = points;
        entry.LastRound = round;
        entry.Favours = favours;
        entry.Peak = peak;
        entry.Updated = DateTime.UtcNow;
        await db.DbContext.SaveChangesAsync(cancel);
    }

    public async Task<List<WGStoredContractStory>> GetContractStoriesAsync(Guid userId, string character, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgateContractStory
            .Where(s => s.PlayerUserId == userId && s.CharacterName == character)
            .Select(s => new WGStoredContractStory(s.Story, s.Chapters))
            .ToListAsync(cancel);
    }

    public async Task SetContractStoryAsync(Guid userId, string character, string story, int chapters, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var entry = await db.DbContext.WolfgateContractStory
            .SingleOrDefaultAsync(s => s.PlayerUserId == userId && s.CharacterName == character && s.Story == story, cancel);

        if (entry == null)
        {
            entry = new WolfgateContractStory { PlayerUserId = userId, CharacterName = character, Story = story };
            db.DbContext.WolfgateContractStory.Add(entry);
        }

        entry.Chapters = chapters;
        entry.Updated = DateTime.UtcNow;
        await db.DbContext.SaveChangesAsync(cancel);
    }

    /// <summary>Moves a character's rows to a new name in one transaction; a retry moves nothing once the old name is empty.</summary>
    public async Task<int> RenameContractCharacterAsync(Guid userId, string from, string to, bool retry = false, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var context = db.DbContext;
        await using var transaction = await context.Database.BeginTransactionAsync(cancel);
        var standing = await context.WolfgateContractStanding
            .Where(s => s.PlayerUserId == userId && (s.CharacterName == from || s.CharacterName == to))
            .ToListAsync(cancel);
        var stories = await context.WolfgateContractStory
            .Where(s => s.PlayerUserId == userId && (s.CharacterName == from || s.CharacterName == to))
            .ToListAsync(cancel);
        if (retry && !standing.Any(s => s.CharacterName == from) && !stories.Any(s => s.CharacterName == from))
            return 0;

        // Rows under the new name are a character no longer there; they go even when nothing moves in their place.
        context.WolfgateContractStanding.RemoveRange(standing.Where(s => s.CharacterName == to));
        context.WolfgateContractStory.RemoveRange(stories.Where(s => s.CharacterName == to));
        await context.SaveChangesAsync(cancel);

        var moved = 0;
        foreach (var row in standing.Where(s => s.CharacterName == from))
        {
            row.CharacterName = to;
            row.Updated = DateTime.UtcNow;
            moved++;
        }

        foreach (var row in stories.Where(s => s.CharacterName == from))
        {
            row.CharacterName = to;
            row.Updated = DateTime.UtcNow;
            moved++;
        }

        await context.SaveChangesAsync(cancel);
        await transaction.CommitAsync(cancel);
        return moved;
    }
}
