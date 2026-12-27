using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared._WG.GhostHide;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// Whom players hid from their own ghost, kept between rounds.
public abstract partial class ServerDbBase
{
    public async Task<List<WolfgateGhostHide>> GetGhostHidesAsync(Guid player, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var hides = await db.DbContext.WolfgateGhostHide.AsNoTracking()
            .Where(hide => hide.PlayerUserId == player)
            .OrderBy(hide => hide.Id)
            .ToListAsync(cancel);
        hides.ForEach(NormalizeGhostHide);
        return hides;
    }

    public async Task<List<WGGhostHideRow>> GetGhostHideRowsAsync(int limit, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;

        // Requests first, so that they are in however many hides there are.
        var hides = await ctx.WolfgateGhostHide.AsNoTracking()
            .Where(hide => hide.UndoneAt == null)
            .OrderBy(hide => hide.RequestedAt == null)
            .ThenByDescending(hide => hide.Id)
            .Take(limit)
            .Select(hide => new
            {
                Hide = hide,
                Player = ctx.Player.Where(player => player.UserId == hide.PlayerUserId).Select(player => player.LastSeenUserName).FirstOrDefault(),
                Hidden = ctx.Player.Where(player => player.UserId == hide.HiddenUserId).Select(player => player.LastSeenUserName).FirstOrDefault(),
            })
            .ToListAsync(cancel);

        var rows = new List<WGGhostHideRow>(hides.Count);
        foreach (var row in hides)
        {
            var hide = row.Hide;
            NormalizeGhostHide(hide);
            rows.Add(new WGGhostHideRow(hide.Id, row.Player ?? hide.PlayerUserId.ToString(), hide.PlayerCharacter,
                row.Hidden ?? hide.HiddenUserId.ToString(), hide.HiddenCharacter, hide.Note, hide.CreatedAt, hide.RequestedAt));
        }

        return rows;
    }

    public async Task<int> AddGhostHideAsync(WolfgateGhostHide hide, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        db.DbContext.WolfgateGhostHide.Add(hide);
        await db.DbContext.SaveChangesAsync(cancel);
        return hide.Id;
    }

    public async Task RequestGhostHideUndoAsync(int id, DateTime at, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        await db.DbContext.WolfgateGhostHide
            .Where(hide => hide.Id == id && hide.RequestedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(hide => hide.RequestedAt, at), cancel);
    }

    public async Task<WolfgateGhostHide?> UndoGhostHideAsync(int id, DateTime at, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var hide = await db.DbContext.WolfgateGhostHide.SingleOrDefaultAsync(row => row.Id == id && row.UndoneAt == null, cancel);
        if (hide == null)
            return null;

        hide.UndoneAt = at;
        await db.DbContext.SaveChangesAsync(cancel);
        return hide;
    }

    public async Task DeleteGhostHidesAsync(IReadOnlyCollection<int> ids, CancellationToken cancel = default)
    {
        var gone = ids.ToList();
        await using var db = await GetDb(cancel);
        await db.DbContext.WolfgateGhostHide.Where(hide => gone.Contains(hide.Id)).ExecuteDeleteAsync(cancel);
    }

    private void NormalizeGhostHide(WolfgateGhostHide hide)
    {
        hide.CreatedAt = NormalizeDatabaseTime(hide.CreatedAt);
        hide.RequestedAt = NormalizeDatabaseTime(hide.RequestedAt);
        hide.UndoneAt = NormalizeDatabaseTime(hide.UndoneAt);
    }
}
