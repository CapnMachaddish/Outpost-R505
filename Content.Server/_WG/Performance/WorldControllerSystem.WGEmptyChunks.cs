using System.Diagnostics.CodeAnalysis;
using Content.Server.Worldgen.Components;
using Content.Server.Worldgen.Components.Debris;
using Content.Server.Worldgen.Systems.Debris;
using Robust.Shared.Configuration;
using Robust.Shared.Utility;

namespace Content.Server.Worldgen.Systems;

/// <summary>Server cvars for world chunks that hold nothing.</summary>
[CVarDefs]
public sealed class WGEmptyChunkCVars
{
    /// <summary>
    /// Whether a loaded world chunk that laid out no debris is kept as data in place of an entity. Off keeps an entity
    /// for every loaded chunk. Applies to chunks loaded from then on.
    /// </summary>
    public static readonly CVarDef<bool> EmptyChunksAsData =
        CVarDef.Create("wg.worldgen.empty_chunks_as_data", true, CVar.SERVERONLY);
}

public sealed partial class WorldControllerSystem
{
    [Dependency] private DebrisFeaturePlacerSystem _wgPlacer = default!;

    /// <summary>A loaded chunk with nothing in it: who loads it, and since when nobody has.</summary>
    private sealed class WGEmptyChunk
    {
        public List<EntityUid>? Loaders;
        public TimeSpan? UnneededSince;
    }

    /// <summary>The loaded chunks of each world map that have no entity.</summary>
    private readonly Dictionary<EntityUid, Dictionary<Vector2i, WGEmptyChunk>> _wgEmptyChunks = new();
    private readonly List<Vector2i> _wgEmptyGone = new();
    private readonly List<EntityUid> _wgEmptyMapsGone = new();
    private bool _wgEmptyAsData;

    private void WGInitializeEmptyChunks()
    {
        Subs.CVar(_wgCfg, WGEmptyChunkCVars.EmptyChunksAsData, value => _wgEmptyAsData = value, true);
    }

    /// <summary>Who loads the chunk at these coordinates. False if it isn't loaded; asking never makes a chunk.</summary>
    public bool WGTryGetLoaders(EntityUid map, Vector2i coords, WorldControllerComponent controller, [NotNullWhen(true)] out List<EntityUid>? loaders)
    {
        loaders = null;
        if (controller.Chunks.TryGetValue(coords, out var chunk))
            loaders = CompOrNull<LoadedChunkComponent>(chunk)?.Loaders;
        else if (_wgEmptyChunks.TryGetValue(map, out var empties) && empties.TryGetValue(coords, out var empty))
            loaders = empty.Loaders;

        return loaders != null;
    }

    /// <summary>How many chunks of a map are loaded, as entities and as data.</summary>
    public (int Entities, int Data) WGCountLoaded(EntityUid map)
    {
        var entities = 0;
        if (TryComp<WorldControllerComponent>(map, out var controller))
        {
            foreach (var chunk in controller.Chunks.Values)
            {
                if (WGIsLoaded(chunk))
                    entities++;
            }
        }

        return (entities, _wgEmptyChunks.TryGetValue(map, out var empties) ? empties.Count : 0);
    }

    private int WGCountEmpty()
    {
        var count = 0;
        foreach (var empties in _wgEmptyChunks.Values)
        {
            count += empties.Count;
        }

        return count;
    }

    /// <summary>
    /// Deletes a chunk that has just loaded and laid out nothing, and remembers that it is loaded. Nearly every chunk
    /// is one of these: the server held 20,554 on 26 December and a few hundred rock grids.
    /// </summary>
    private void WGFoldEmpty(EntityUid map, Vector2i coords, EntityUid chunk, List<EntityUid> loaders)
    {
        if (!_wgEmptyAsData || TryComp<DebrisFeaturePlacerControllerComponent>(chunk, out var placer) && placer.OwnedDebris.Count > 0)
            return;

        // Its shutdown takes it off the controller's list.
        Del(chunk);
        _wgEmptyChunks.GetOrNew(map)[coords] = new WGEmptyChunk { Loaders = loaders };
    }

    /// <summary>
    /// Makes a new chunk entity what the data at its coordinates says: loaded, with nothing in it. It is made when a
    /// rock has to belong to the chunk, and must not lay out a field of its own round it.
    /// </summary>
    private void WGUnfoldEmpty(EntityUid map, Vector2i coords, EntityUid chunk)
    {
        if (!_wgEmptyChunks.TryGetValue(map, out var empties) || !empties.Remove(coords, out var empty))
            return;

        _wgPlacer.WGLeaveEmpty(chunk);
        EnsureComp<LoadedChunkComponent>(chunk).Loaders = empty.Loaders;
        if (empty.UnneededSince is { } since)
            _wgUnneededSince[chunk] = since;
    }

    /// <summary>Notes who wants an empty chunk this sweep. False if the chunk isn't one, so that it may need loading.</summary>
    private bool WGRefreshEmpty(EntityUid map, Vector2i coords, List<EntityUid> loaders)
    {
        if (!_wgEmptyChunks.TryGetValue(map, out var empties) || !empties.TryGetValue(coords, out var empty))
            return false;

        empty.Loaders = loaders;
        return true;
    }

    /// <summary>
    /// Forgets the empty chunks nothing has wanted for the unload grace, and those of maps that are gone. One that is
    /// wanted again after that loads as a new chunk, and may get debris then, as an unloaded entity would.
    /// </summary>
    private void WGUnloadEmpty()
    {
        var now = _gameTiming.CurTime;
        foreach (var (map, empties) in _wgEmptyChunks)
        {
            if (!_chunksToLoad.TryGetValue(map, out var wanted))
            {
                _wgEmptyMapsGone.Add(map);
                continue;
            }

            foreach (var (coords, empty) in empties)
            {
                if (wanted.ContainsKey(coords))
                {
                    empty.UnneededSince = null;
                    continue;
                }

                var since = empty.UnneededSince ?? now;
                empty.UnneededSince = since;
                if (now - since >= _wgUnloadGrace)
                    _wgEmptyGone.Add(coords);
            }

            foreach (var coords in _wgEmptyGone)
            {
                empties.Remove(coords);
            }

            _wgEmptyGone.Clear();
        }

        foreach (var map in _wgEmptyMapsGone)
        {
            _wgEmptyChunks.Remove(map);
        }

        _wgEmptyMapsGone.Clear();
    }
}
