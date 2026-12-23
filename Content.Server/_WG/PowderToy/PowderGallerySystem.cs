using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared._WG.PowderToy;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.PowderToy;

/// <summary>
/// The Powder Toy's shared gallery, kept in the database between rounds. The list of creations stays in memory; saves
/// and thumbnails load on demand. The game runs on clients, so the server holds saves without understanding them, and
/// clients check what they open.
/// </summary>
public sealed partial class PowderGallerySystem : EntitySystem
{
    private const int PagesPerMinute = 90;
    private const int ThumbnailsPerMinute = 600;
    private const int LikesPerMinute = 60;
    private const int SharesPerMinute = 6;
    private const int MaxCachedThumbnails = 256;

    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private ISharedPlayerManager _players = default!;

    /// <summary>Every creation, removed ones included.</summary>
    private readonly Dictionary<int, WolfgatePowderCreationInfo> _creations = new();

    private readonly Dictionary<int, byte[]> _thumbnails = new();

    /// <summary>What each connected player gave a +1, once loaded.</summary>
    private readonly Dictionary<NetUserId, HashSet<int>> _liked = new();

    private readonly Dictionary<(NetUserId User, string What), (TimeSpan Start, int Count)> _uses = new();
    private readonly HashSet<(NetUserId User, int Creation)> _liking = new();
    private readonly HashSet<NetUserId> _sharing = new();

    /// <summary>When authors shared what they have since deleted, which still counts towards the day's limit.</summary>
    private readonly Dictionary<Guid, List<DateTime>> _deleted = new();

    /// <summary>The list has loaded from the database.</summary>
    public bool Loaded { get; private set; }

    private bool Available => Loaded && _cfg.GetCVar(PowderGalleryCVars.Enabled);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<PowderGalleryRequestEvent>(OnRequest);
        SubscribeNetworkEvent<PowderGalleryThumbnailRequestEvent>(OnThumbnailRequest);
        SubscribeNetworkEvent<PowderGalleryOpenEvent>(OnOpen);
        SubscribeNetworkEvent<PowderGalleryShareEvent>(OnShare);
        SubscribeNetworkEvent<PowderGalleryLikeEvent>(OnLike);
        SubscribeNetworkEvent<PowderGalleryRemoveEvent>(OnRemove);
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
        LoadCreations();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.Disconnected)
            return;

        _liked.Remove(args.Session.UserId);
        foreach (var key in _uses.Keys.Where(k => k.User == args.Session.UserId).ToList())
        {
            _uses.Remove(key);
        }
    }

    private async void LoadCreations()
    {
        try
        {
            foreach (var creation in await _db.GetPowderCreationsAsync())
            {
                _creations[creation.Id] = creation;
            }

            Loaded = true;
        }
        catch (Exception e)
        {
            Log.Error($"Loading the Powder Toy gallery threw: {e}");
        }
    }

    /// <summary>One page of what a player is looking for.</summary>
    public async Task<PowderGalleryPageEvent> GetPage(NetUserId user, int request, PowderGallerySort sort, string search, int page)
    {
        var liked = await GetLiked(user);
        if (!Available || liked == null)
            return new PowderGalleryPageEvent(request, new List<PowderGalleryEntry>(), 0, 1, 0, false);

        var words = PowderGalleryRules.Clean(search, PowderGalleryRules.MaxSearch).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = _creations.Values.Where(c => !c.Removed
                                                 && (sort != PowderGallerySort.Yours || c.Author == user.UserId)
                                                 && words.All(word => Matches(c, word)));
        var sorted = (sort == PowderGallerySort.Top
                ? found.OrderByDescending(c => c.Likes).ThenByDescending(c => c.CreatedAt)
                : found.OrderByDescending(c => c.CreatedAt))
            .ThenByDescending(c => c.Id)
            .ToList();

        var pages = Math.Max(1, (sorted.Count + PowderGalleryRules.PageSize - 1) / PowderGalleryRules.PageSize);
        page = Math.Clamp(page, 0, pages - 1);
        var entries = sorted.Skip(page * PowderGalleryRules.PageSize)
            .Take(PowderGalleryRules.PageSize)
            .Select(c => new PowderGalleryEntry(c.Id, c.Title, c.Description, c.AuthorName, c.Particles, c.CreatedAt, c.Likes,
                liked.Contains(c.Id), c.Author == user.UserId))
            .ToList();
        return new PowderGalleryPageEvent(request, entries, page, pages, sorted.Count, true);
    }

    /// <summary>Adds a creation to the gallery.</summary>
    public async Task<PowderShareResult> Share(NetUserId user, string userName, string title, string description, int particles,
        byte[] save, byte[] thumbnail)
    {
        if (!Available)
            return PowderShareResult.Unavailable;

        title = PowderGalleryRules.Clean(title, PowderGalleryRules.MaxTitle);
        description = PowderGalleryRules.Clean(description, PowderGalleryRules.MaxDescription);
        if (title.Length == 0)
            return PowderShareResult.NoTitle;

        if (!PowderGalleryRules.IsSave(save) || PowderGalleryRules.UnpackThumbnail(thumbnail) == null)
            return PowderShareResult.Invalid;

        var hash = Convert.ToHexString(SHA256.HashData(save)).ToLowerInvariant();
        if (_creations.Values.FirstOrDefault(c => c.Hash == hash) is { } known)
            return known.Removed ? PowderShareResult.Removed : PowderShareResult.Known;

        // One a moderator removed still counts, so that removing it doesn't make room for another.
        var own = _creations.Values.Where(c => c.Author == user.UserId).ToList();
        var most = _cfg.GetCVar(PowderGalleryCVars.MaxCreations);
        if (most > 0 && own.Count >= most)
            return PowderShareResult.TooMany;

        var daily = _cfg.GetCVar(PowderGalleryCVars.DailyShares);
        var since = DateTime.UtcNow - TimeSpan.FromDays(1);
        var shared = own.Count(c => c.CreatedAt > since);
        if (_deleted.TryGetValue(user.UserId, out var deleted))
        {
            deleted.RemoveAll(time => time <= since);
            shared += deleted.Count;
        }

        if (daily > 0 && shared >= daily)
            return PowderShareResult.DailyLimit;

        // The checks above don't see a share that is still being written.
        if (!_sharing.Add(user))
            return PowderShareResult.Unavailable;

        try
        {
            var row = new WolfgatePowderCreation
            {
                AuthorUserId = user.UserId,
                AuthorName = userName,
                Title = title,
                Description = description,
                Hash = hash,
                Particles = Math.Clamp(particles, 0, PowderGalleryRules.MaxParticles),
                Save = save,
                Thumbnail = thumbnail,
                CreatedAt = DateTime.UtcNow,
            };
            if (await _db.AddPowderCreationAsync(row) is not { } id)
                return PowderShareResult.Known;

            _creations[id] = new WolfgatePowderCreationInfo(id, user.UserId, userName, title, description, hash, row.Particles,
                row.CreatedAt, false, 0);
            _adminLog.Add(LogType.WGPowderToy, LogImpact.Low,
                $"{userName} shared Powder Toy creation {id}, \"{title}\": \"{description}\"");
            return PowderShareResult.Shared;
        }
        catch (Exception e)
        {
            Log.Error($"Saving a Powder Toy creation threw: {e}");
            return PowderShareResult.Unavailable;
        }
        finally
        {
            _sharing.Remove(user);
        }
    }

    /// <summary>Gives a creation a player's +1 or takes it back. Null when it can't be done, as with their own.</summary>
    public async Task<PowderGalleryLikedEvent?> SetLiked(NetUserId user, int id, bool on)
    {
        var liked = await GetLiked(user);
        if (!Available || liked == null || !TryGet(id, out var creation) || creation.Author == user.UserId)
            return null;

        if (!_liking.Add((user, id)))
            return null;

        try
        {
            var changed = await _db.SetPowderLikeAsync(id, user.UserId, on);
            if (on)
                liked.Add(id);
            else
                liked.Remove(id);

            if (!_creations.TryGetValue(id, out creation))
                return null;

            // Counted here, since two answers from the database can arrive the other way round.
            if (changed)
                _creations[id] = creation = creation with { Likes = creation.Likes + (on ? 1 : -1) };

            return new PowderGalleryLikedEvent(id, creation.Likes, on);
        }
        catch (Exception e)
        {
            Log.Error($"Changing a +1 on Powder Toy creation {id} threw: {e}");
            return null;
        }
        finally
        {
            _liking.Remove((user, id));
        }
    }

    /// <summary>A creation's save, or null when there is none to open.</summary>
    public async Task<byte[]?> GetSave(int id)
    {
        if (!Available || !TryGet(id, out _))
            return null;

        try
        {
            var save = await _db.GetPowderSaveAsync(id);

            // It may have been removed in the meantime.
            return TryGet(id, out _) ? save : null;
        }
        catch (Exception e)
        {
            Log.Error($"Loading Powder Toy creation {id} threw: {e}");
            return null;
        }
    }

    /// <summary>Deletes a player's own creation.</summary>
    public async Task<bool> Delete(NetUserId user, int id)
    {
        if (!TryGet(id, out var creation) || creation.Author != user.UserId)
            return false;

        try
        {
            await _db.DeletePowderCreationAsync(id);
        }
        catch (Exception e)
        {
            Log.Error($"Deleting Powder Toy creation {id} threw: {e}");
            return false;
        }

        _creations.Remove(id);
        _thumbnails.Remove(id);
        _deleted.GetOrNew(creation.Author).Add(creation.CreatedAt);
        _adminLog.Add(LogType.WGPowderToy, LogImpact.Low,
            $"{creation.AuthorName} deleted their Powder Toy creation {id}, \"{creation.Title}\"");
        return true;
    }

    /// <summary>
    /// Hides a creation as a moderator, or puts it back. It stays in the database, so that the same one can't be shared
    /// again.
    /// </summary>
    public async Task<bool> SetRemoved(int id, bool removed, string actor)
    {
        if (!_creations.TryGetValue(id, out var creation))
            return false;

        try
        {
            if (!await _db.SetPowderCreationRemovedAsync(id, removed))
                return false;
        }
        catch (Exception e)
        {
            Log.Error($"Hiding Powder Toy creation {id} threw: {e}");
            return false;
        }

        // Its author may have deleted it in the meantime.
        if (!_creations.TryGetValue(id, out creation))
            return false;

        _creations[id] = creation with { Removed = removed };
        _adminLog.Add(LogType.WGPowderToy, LogImpact.Medium,
            $"{actor} {(removed ? "removed" : "restored")} Powder Toy creation {id}, \"{creation.Title}\" by {creation.AuthorName}");
        return true;
    }

    private bool TryGet(int id, out WolfgatePowderCreationInfo creation)
    {
        return _creations.TryGetValue(id, out creation!) && !creation.Removed;
    }

    private static bool Matches(WolfgatePowderCreationInfo creation, string word)
    {
        return creation.Title.Contains(word, StringComparison.OrdinalIgnoreCase)
               || creation.AuthorName.Contains(word, StringComparison.OrdinalIgnoreCase)
               || creation.Description.Contains(word, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<HashSet<int>?> GetLiked(NetUserId user)
    {
        if (_liked.TryGetValue(user, out var liked))
            return liked;

        try
        {
            var loaded = (await _db.GetPowderLikesAsync(user.UserId)).ToHashSet();

            // Another request may have loaded them first, and a +1 may have changed since.
            return _liked.TryAdd(user, loaded) ? loaded : _liked[user];
        }
        catch (Exception e)
        {
            Log.Error($"Loading {user}'s Powder Toy +1s threw: {e}");
            return null;
        }
    }

    /// <summary>Counts a use against a limit per minute. False when the player is over it.</summary>
    private bool TakeUse(ICommonSession session, string what, int most)
    {
        var key = (session.UserId, what);
        var now = _timing.RealTime;
        if (!_uses.TryGetValue(key, out var window) || now - window.Start > TimeSpan.FromMinutes(1))
            window = (now, 0);

        if (window.Count >= most)
            return false;

        _uses[key] = (window.Start, window.Count + 1);
        return true;
    }

    private void Send(EntityEventArgs message, ICommonSession session)
    {
        if (session.Status is SessionStatus.Connected or SessionStatus.InGame)
            RaiseNetworkEvent(message, session);
    }

    private async void OnRequest(PowderGalleryRequestEvent ev, EntitySessionEventArgs args)
    {
        if (TakeUse(args.SenderSession, "page", PagesPerMinute))
            Send(await GetPage(args.SenderSession.UserId, ev.Request, ev.Sort, ev.Search, ev.Page), args.SenderSession);
    }

    private async void OnThumbnailRequest(PowderGalleryThumbnailRequestEvent ev, EntitySessionEventArgs args)
    {
        // A modified client can send no list at all.
        if (ev.Ids is null)
            return;

        foreach (var id in ev.Ids.Take(PowderGalleryRules.PageSize).Distinct().ToList())
        {
            if (!TryGet(id, out _) || !TakeUse(args.SenderSession, "thumbnail", ThumbnailsPerMinute))
                continue;

            if (!_thumbnails.TryGetValue(id, out var thumbnail))
            {
                try
                {
                    thumbnail = await _db.GetPowderThumbnailAsync(id);
                }
                catch (Exception e)
                {
                    Log.Error($"Loading the thumbnail of Powder Toy creation {id} threw: {e}");
                }

                // It may have been removed while it loaded.
                if (thumbnail == null || !TryGet(id, out _))
                    continue;

                if (_thumbnails.Count >= MaxCachedThumbnails)
                    _thumbnails.Clear();

                _thumbnails[id] = thumbnail;
            }

            Send(new PowderGalleryThumbnailEvent(id, thumbnail), args.SenderSession);
        }
    }

    private async void OnOpen(PowderGalleryOpenEvent ev, EntitySessionEventArgs args)
    {
        var allowed = TakeUse(args.SenderSession, "open", _cfg.GetCVar(PowderGalleryCVars.OpensPerMinute));
        var save = allowed ? await GetSave(ev.Id) : null;
        Send(new PowderGallerySaveEvent(ev.Id, TryGet(ev.Id, out var creation) ? creation.Title : string.Empty, save), args.SenderSession);
    }

    private async void OnShare(PowderGalleryShareEvent ev, EntitySessionEventArgs args)
    {
        var result = TakeUse(args.SenderSession, "share", SharesPerMinute)
            ? await Share(args.SenderSession.UserId, args.SenderSession.Name, ev.Title, ev.Description, ev.Particles, ev.Save, ev.Thumbnail)
            : PowderShareResult.Unavailable;
        Send(new PowderGalleryShareResultEvent(result), args.SenderSession);
    }

    private async void OnLike(PowderGalleryLikeEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        var answer = TakeUse(session, "like", LikesPerMinute) ? await SetLiked(session.UserId, ev.Id, ev.Liked) : null;

        // Refused: say how it stands, or the button stays as the player left it.
        if (answer == null && TryGet(ev.Id, out var creation))
            answer = new PowderGalleryLikedEvent(ev.Id, creation.Likes, _liked.TryGetValue(session.UserId, out var liked) && liked.Contains(ev.Id));

        Send(answer != null ? answer : new PowderGalleryRemovedEvent(ev.Id), session);
    }

    private async void OnRemove(PowderGalleryRemoveEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        var removed = await Delete(session.UserId, ev.Id)
                      || _admin.HasAdminFlag(session, AdminFlags.Moderator) && await SetRemoved(ev.Id, true, session.Name);
        if (removed)
            Send(new PowderGalleryRemovedEvent(ev.Id), session);
    }
}
