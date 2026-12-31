using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Content.Shared._WG.Contracts;
using Content.Shared.Mind.Components;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.Contracts;

/// <summary>Saves standing, favours and peak per character, and drifts bad standing toward neutral once a round.</summary>
public sealed partial class WGContractSystem
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private GameTicker _ticker = default!;

    /// <summary>Characters whose stored standing has been read this round.</summary>
    private readonly HashSet<WGContractHolder> _loaded = new();

    /// <summary>Characters whose stored standing is being read, by the number of the read; changes wait in memory until it arrives.</summary>
    private readonly Dictionary<WGContractHolder, int> _loading = new();

    /// <summary>Numbers each read, so one dropped by a rename can't land once a newer read of the name has begun.</summary>
    private int _reads;

    /// <summary>Saves run in order, so two changes to a new row cannot both insert it.</summary>
    private Task _saves = Task.CompletedTask;

    /// <summary>Whether the ordered standing and story writes have reached the database.</summary>
    internal bool SavesComplete => _saves.IsCompleted;

    /// <summary>Waits for the saves queued before, so one that failed can't stop every save after it.</summary>
    private async Task AfterSaves(Task previous)
    {
        try
        {
            await previous;
        }
        catch (Exception e)
        {
            Log.Error($"A queued contract save failed: {e}");
        }
    }

    /// <summary>Bumped each round, so a load that finishes after a restart is dropped.</summary>
    private int _generation;

    /// <summary>Characters paid their retainers this round.</summary>
    private readonly HashSet<WGContractHolder> _retainersPaid = new();

    /// <summary>Characters read while away, with the contractors whose drift they still owe.</summary>
    private readonly Dictionary<WGContractHolder, List<string>> _unmended = new();

    private void InitializePersistence()
    {
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawned);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<MindContainerComponent, MindAddedMessage>(OnMindAdded);
    }

    private void OnPlayerSpawned(PlayerSpawnCompleteEvent ev)
    {
        EnsureLoaded(new WGContractHolder(ev.Player.UserId, ev.Profile.Name));
    }

    /// <summary>Loads standing when a mind enters a body; attach alone covers returning to one, since the session attaches before the mind is set.</summary>
    private void OnMindAdded(EntityUid uid, MindContainerComponent component, MindAddedMessage args)
    {
        if (HolderOf(uid) is { } holder)
            EnsureLoaded(holder);
    }

    private void OnPlayerAttached(PlayerAttachedEvent ev)
    {
        if (HolderOf(ev.Entity) is { } holder)
            EnsureLoaded(holder);
    }

    /// <summary>Starts loading a character's stored standing and stories this round, if that hasn't begun.</summary>
    public void EnsureLoaded(WGContractHolder holder)
    {
        if (_loaded.Contains(holder))
        {
            // Loaded while away, as by an admin: mended and paid once they are in the round.
            Mend(holder);
            PayRetainers(holder);
        }

        // Each read is started on its own, so one that failed, or was dropped by a rename, is made again.
        if (!_loaded.Contains(holder) && !_loading.ContainsKey(holder))
            _ = LoadStanding(holder);

        if (!_storiesLoaded.Contains(holder) && !_storiesLoading.ContainsKey(holder))
            _ = LoadStories(holder);
    }

    [Dependency] private Content.Server._WG.SideServer.WGSideServerManager _side = default!;

    /// <summary>Why nothing that moves standing can be done here, or null on a server that saves it.</summary>
    private string? SideRefusal() => _side.IsSide ? Loc.GetString("wg-side-only-main") : null;

    /// <summary>Whether a character's stored standing has been read this round.</summary>
    public bool StandingLoaded(WGContractHolder holder) => _loaded.Contains(holder);

    /// <summary>Loads a character's stored standing and favours, lets bad standing recover, and merges them, once per round.</summary>
    public async Task LoadStanding(WGContractHolder holder)
    {
        if (_loaded.Contains(holder) || _loading.ContainsKey(holder))
            return;

        var read = ++_reads;
        _loading[holder] = read;
        var generation = _generation;
        List<WGStoredContractStanding> stored;
        try
        {
            // After every write already queued, a rename's move among them, so the rows are read where they are now.
            await _saves;
            stored = await _db.GetContractStandingAsync(holder.User, holder.Character);
        }
        catch (Exception e)
        {
            Log.Error($"Could not load contract standing for {holder.Character} ({holder.User}): {e}");
            // Unread standing must not overwrite the stored row.
            if (generation == _generation)
                EndRead(_loading, holder, read);
            return;
        }

        // A rename this round moved the record and reads it again under the new name.
        if (generation != _generation || !EndRead(_loading, holder, read))
            return;

        _loaded.Add(holder);

        var round = _ticker.RoundId;
        var table = Table;
        var standing = _standing.GetOrNew(holder);
        var favours = _favours.GetOrNew(holder);
        var peaks = _peaks.GetOrNew(holder);
        var changed = standing.Where(pair => pair.Value != 0).Select(pair => pair.Key).ToHashSet();
        changed.UnionWith(favours.Where(pair => pair.Value != 0).Select(pair => pair.Key));

        // Only characters in the round drift.
        var present = MobOf(holder) is not null;
        foreach (var row in stored)
        {
            var points = row.Points;
            if (row.LastRound != round && _proto.TryIndex<WGContractorPrototype>(row.Contractor, out var contractor))
            {
                if (present)
                    points = Drifted(points, contractor.Drift);
                else if (Drifted(points, contractor.Drift) != points)
                    _unmended.GetOrNew(holder).Add(row.Contractor);
            }

            if (points != row.Points)
                Note(holder, row.Contractor, points - row.Points, Loc.GetString("wg-contract-ledger-mended"));

            if (points != row.Points || present && row.LastRound != round)
                changed.Add(row.Contractor);

            standing[row.Contractor] = Math.Clamp(points + standing.GetValueOrDefault(row.Contractor), table.Min, table.Max);
            favours[row.Contractor] = Math.Clamp(row.Favours + favours.GetValueOrDefault(row.Contractor), 0, table.MaxFavours);
            peaks[row.Contractor] = Math.Max(row.Peak, peaks.GetValueOrDefault(row.Contractor));
        }

        // Pre-load changes are this round's, so ranks reached or favours lost are counted now.
        foreach (var (contractor, points) in standing.ToList())
        {
            if (favours.GetValueOrDefault(contractor) > 0 && points < table.FavoursFrom || points > peaks.GetValueOrDefault(contractor))
            {
                SettleFavours(holder, contractor, points);
                changed.Add(contractor);
            }
        }

        foreach (var contractor in changed)
        {
            SaveStanding(holder, contractor);
        }

        PayRetainers(holder);
        RefreshHullProgress(holder);
        _dirty = true;
    }

    /// <summary>A character read while away has come in: the bad standing they were yet to recover this round recovers now.</summary>
    private void Mend(WGContractHolder holder)
    {
        if (MobOf(holder) is null || !_unmended.Remove(holder, out var contractors))
            return;

        foreach (var id in contractors)
        {
            if (!_proto.TryIndex<WGContractorPrototype>(id, out var contractor))
                continue;

            var before = Standing(holder, id);
            var after = Drifted(before, contractor.Drift);
            if (after == before)
                continue;

            _standing.GetOrNew(holder)[id] = after;
            Note(holder, id, after - before, Loc.GetString("wg-contract-ledger-mended"));
            SaveStanding(holder, id);
        }

        _dirty = true;
    }

    /// <summary>Ends a read if it is still the one under way for the character. Returns whether it was.</summary>
    private static bool EndRead(Dictionary<WGContractHolder, int> reads, WGContractHolder holder, int read)
    {
        return reads.TryGetValue(holder, out var current) && current == read && reads.Remove(holder);
    }

    /// <summary>Pays a character's retainers once a round, once their standing is read and they are in the round.</summary>
    private void PayRetainers(WGContractHolder holder)
    {
        // Each round on the main server pays them. A side server's would pay them again.
        if (_side.IsSide || !_loaded.Contains(holder) || MobOf(holder) is null || !_retainersPaid.Add(holder))
            return;

        // Only the largest few: a veteran ranked high with many contractors draws no more than the table allows.
        var retainers = _proto.EnumeratePrototypes<WGContractorPrototype>()
            .Select(c => (Contractor: c, Retainer: RankWith(holder, c.ID).Retainer))
            .Where(r => r.Retainer > 0)
            .OrderByDescending(r => r.Retainer)
            .ThenByDescending(r => Standing(holder, r.Contractor.ID))
            .Take(Math.Max(0, Table.RetainerContractors));
        foreach (var (contractor, retainer) in retainers)
        {
            Pay(holder, retainer, Loc.GetString(contractor.Name));
            Tell(holder, Loc.GetString("wg-contract-retainer", ("contractor", Loc.GetString(contractor.Name)), ("pay", retainer)));
            _adminLog.Add(Content.Shared.Database.LogType.Action, Content.Shared.Database.LogImpact.Low,
                $"{holder.Character} ({holder.User}) was paid a {retainer} retainer by {contractor.ID}");
        }
    }

    /// <summary>Bad standing moved up toward neutral by up to <paramref name="drift"/>; good standing is kept as earned.</summary>
    public static int Drifted(int points, int drift) =>
        points < 0 ? Math.Min(0, points + drift) : points;

    /// <summary>Stores one standing, once the character's stored standing has been read.</summary>
    private void SaveStanding(WGContractHolder holder, string contractor)
    {
        if (_side.IsSide || !_loaded.Contains(holder))
            return;

        var points = Standing(holder, contractor);
        var favours = Favours(holder, contractor);
        var peak = Math.Max(Peak(holder, contractor), points);
        var round = _ticker.RoundId;
        var previous = _saves;
        _saves = Save();

        async Task Save()
        {
            await AfterSaves(previous);
            try
            {
                await _db.SetContractStandingAsync(holder.User, holder.Character, contractor, points, round, favours, peak);
            }
            catch (Exception e)
            {
                Log.Error($"Could not save contract standing for {holder.Character} ({holder.User}) with {contractor}: {e}");
            }
        }
    }
}
