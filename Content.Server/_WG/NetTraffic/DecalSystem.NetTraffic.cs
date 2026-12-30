using Robust.Shared.Player;

namespace Content.Server.Decals;

public sealed partial class DecalSystem
{
    /// <summary>
    /// Ticks between decal sends to players; chunks dirtied in between wait and go in one message. Chunks are sent a
    /// chunk's width past the edge of view, so one coming into view has arrived before it is seen.
    /// </summary>
    public const int WgDecalFlushTicks = 3;

    /// <summary>Chunks dirtied since the last send, per grid.</summary>
    private readonly Dictionary<NetEntity, HashSet<Vector2i>> _wgPendingChunks = new();

    private int _wgDecalTicks;
    private bool _wgDecalFlush;

    /// <summary>The entities each player saw through at their last update, and the maps those were on, hashed.</summary>
    private readonly Dictionary<ICommonSession, int> _wgDecalViews = new();

    /// <summary>
    /// Whether to update a player this tick: every player on a send tick, and in between one who has moved to another
    /// map, body or camera, so the decals of a new place come with it.
    /// </summary>
    private bool WgDecalsDue(ICommonSession session)
    {
        var view = new HashCode();
        if (session.AttachedEntity is { } attached)
            AddView(attached);
        foreach (var uid in session.ViewSubscriptions)
        {
            AddView(uid);
        }

        var hash = view.ToHashCode();
        if (!_wgDecalFlush && _wgDecalViews.TryGetValue(session, out var last) && last == hash)
            return false;

        _wgDecalViews[session] = hash;
        return true;

        void AddView(EntityUid uid)
        {
            view.Add(uid);
            view.Add(TryComp(uid, out TransformComponent? xform) ? xform.MapUid : null);
        }
    }

    /// <summary>Whether a grid is on a map the player looks at. Off them all, its chunks are sent anew if it comes back.</summary>
    private bool WgSeesMapOf(ICommonSession session, EntityUid grid)
    {
        var map = Transform(grid).MapUid;
        if (session.AttachedEntity is { } attached && TryComp(attached, out TransformComponent? xform) && xform.MapUid == map)
            return true;

        foreach (var uid in session.ViewSubscriptions)
        {
            if (TryComp(uid, out TransformComponent? view) && view.MapUid == map)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Moves this tick's dirty chunks into the pending set, and on a send tick moves every pending chunk back into
    /// <c>_dirtyChunks</c>.
    /// </summary>
    private void WgGatherDirtyChunks()
    {
        foreach (var (grid, chunks) in _dirtyChunks)
        {
            if (_wgPendingChunks.TryGetValue(grid, out var pending))
                pending.UnionWith(chunks);
            else
                _wgPendingChunks[grid] = chunks;
        }

        _dirtyChunks.Clear();

        _wgDecalFlush = ++_wgDecalTicks >= WgDecalFlushTicks;
        if (!_wgDecalFlush)
            return;

        _wgDecalTicks = 0;
        foreach (var (grid, chunks) in _wgPendingChunks)
        {
            _dirtyChunks[grid] = chunks;
        }

        _wgPendingChunks.Clear();
    }
}
