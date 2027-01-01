using Content.Client._WG.Audio;
using Content.Client.Gameplay;
using Content.Shared._Crescent.SpaceBiomes;
using Content.Shared._Crescent.Vessel;
using Content.Shared.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.Audio;

/// <summary>
/// Ambient music playlist: the next track starts when the last one finishes, each pool plays through a shuffled bag,
/// and grid or biome changes wait a moment so crossing an airlock doesn't flip the music back and forth.
/// </summary>
public sealed partial class ContentAudioSystem
{
    [Dependency] private WGAudioPreloadSystem _wgPreload = default!;

    /// <summary>Seconds a grid or biome change must hold before the music follows it.</summary>
    private const float WgAmbientSwitchDelay = 3f;

    /// <summary>Seconds an ambient track takes to fade out when another replaces it.</summary>
    private const float WgAmbientFadeOut = 4f;

    /// <summary>Seconds past the switch delay a change waits at most for its track to be decoded.</summary>
    private const float WgAmbientSwitchPatience = 5f;

    /// <summary>Seconds into an ambient track that the next one from its pool is decoded, in the background.</summary>
    private const float WgAmbientPreloadDelay = 10f;

    private readonly Dictionary<string, List<string>> _wgAmbientBags = new();
    private string? _wgAmbientLast;
    private EntityUid? _wgAmbientStream;
    private float _wgAmbientPreloadTimer;
    private (string Pool, string Path, string? Before)? _wgAmbientDrawn;

    private bool _wgSwitchPending;
    private float _wgSwitchTimer;
    private EntityUid? _wgPendingGrid;
    private ProtoId<SpaceBiomePrototype>? _wgPendingBiome;

    /// <summary>Queues a grid change; the music follows once it has held for the switch delay.</summary>
    private void WgQueueGridChange(EntityUid? grid)
    {
        WgSeedPending();
        _wgPendingGrid = grid;
        WgRestartSwitchTimer();
        WgPreloadPending();
    }

    /// <summary>Queues a biome change; the music follows once it has held for the switch delay.</summary>
    private void WgQueueBiomeChange(ProtoId<SpaceBiomePrototype> biome)
    {
        WgSeedPending();
        _wgPendingBiome = biome;
        WgRestartSwitchTimer();
        WgPreloadPending();
    }

    /// <summary>Starts a pending change from the current state, so a grid change keeps the biome and vice versa.</summary>
    private void WgSeedPending()
    {
        if (_wgSwitchPending)
            return;

        _wgPendingGrid = _lastGrid;
        _wgPendingBiome = _lastBiome;
    }

    private void WgRestartSwitchTimer()
    {
        _wgSwitchPending = true;
        _wgSwitchTimer = 0f;
    }

    /// <summary>Has the track a queued change would play decoded while the change waits. True once it is, or if none will play.</summary>
    private bool WgPreloadPending()
    {
        return WgPreloadFor(_wgPendingGrid, _wgPendingBiome) is not { } track || _wgPreload.IsReady(track);
    }

    /// <summary>Has the ambient track a grid or biome would play next decoded. Returns it, or null if none will play.</summary>
    private ResPath? WgPreloadFor(EntityUid? grid, ProtoId<SpaceBiomePrototype>? newBiome)
    {
        string pool = _defaultBiomeProto;
        if (TryComp<VesselMusicComponent>(grid, out var vessel))
            pool = vessel.AmbientMusicPrototype;
        else if (newBiome is { } biome && _proto.HasIndex<AmbientMusicPrototype>(biome.Id))
            pool = biome.Id;

        return WgPreloadAmbient(pool);
    }

    private ResPath? WgPreloadAmbient(string pool)
    {
        // Where no ambient music plays, there is nothing to get ready.
        if (_state.CurrentState is not GameplayState || WgOnPlanet() ||
            !_proto.TryIndex<SoundCollectionPrototype>(pool, out var collection))
            return null;

        var path = new ResPath(WgNextAmbientPath(collection));
        _wgPreload.Request(path);
        return path;
    }

    /// <summary>Applies a queued grid or biome change once it has held, and starts the next track when one finishes.</summary>
    private void WgUpdateAmbientPlaylist(float frameTime)
    {
        WgUpdateLatticeMusic(frameTime);

        // Leaving gameplay drops a queued change, so it can't start ambient music in the lobby.
        if (_wgSwitchPending && _state.CurrentState is not GameplayState)
            _wgSwitchPending = false;

        if (_wgSwitchPending)
        {
            _wgSwitchTimer += frameTime;
            // Asked again each frame: a track starting meanwhile can change which is drawn next.
            if (WgPreloadPending() && _wgSwitchTimer >= WgAmbientSwitchDelay ||
                _wgSwitchTimer >= WgAmbientSwitchDelay + WgAmbientSwitchPatience)
            {
                _wgSwitchPending = false;
                SetMusic(_wgPendingGrid, _wgPendingBiome, _lastCombatState);
            }
        }

        if (_wgAmbientStream is not { } stream)
            return;

        // Anything that replaced or stopped the track (combat, the lobby, a planet, round end) ends the playlist.
        if (_ambientMusicStream != stream ||
            _isCombatMusicPlaying ||
            !_replayAmbientMusicBool ||
            _state.CurrentState is not GameplayState)
        {
            _wgAmbientStream = null;
            return;
        }

        if (_wgAmbientPreloadTimer > 0f)
        {
            _wgAmbientPreloadTimer -= frameTime;
            if (_wgAmbientPreloadTimer <= 0f && _musicProto != null)
                WgPreloadAmbient(_musicProto.ID);
        }

        // A finished track despawns itself; a paused one doesn't.
        if (Deleted(stream))
            ReplayAmbientMusic();
    }

    /// <summary>Remembers the ambient track just started so the playlist can follow it.</summary>
    private void WgTrackAmbientStream(bool combatMode)
    {
        _wgAmbientStream = combatMode ? null : _ambientMusicStream;
        _wgAmbientPreloadTimer = WgAmbientPreloadDelay;
        // Combat can end at any moment, and the ambient music comes straight back.
        if (combatMode)
            WgPreloadFor(_lastGrid, _lastBiome);
    }

    /// <summary>Draws from a shuffled bag per pool so every track plays before any repeats, never the same one twice running.</summary>
    private string WgPickAmbientPath(SoundCollectionPrototype collection)
    {
        var path = WgNextAmbientPath(collection);
        var bag = _wgAmbientBags[collection.ID];
        bag.RemoveAt(bag.Count - 1);
        _wgAmbientDrawn = (collection.ID, path, _wgAmbientLast);
        _wgAmbientLast = path;
        return path;
    }

    /// <summary>Puts a drawn track that was kept from playing back on top of its bag.</summary>
    private void WgReturnAmbientPath(string path)
    {
        if (_wgAmbientDrawn is not { } drawn || drawn.Path != path)
            return;

        _wgAmbientBags[drawn.Pool].Add(path);
        _wgAmbientLast = drawn.Before;
        _wgAmbientDrawn = null;
    }

    /// <summary>The track the pool's bag would give next, left in the bag.</summary>
    private string WgNextAmbientPath(SoundCollectionPrototype collection)
    {
        if (!_wgAmbientBags.TryGetValue(collection.ID, out var bag))
        {
            bag = new List<string>();
            _wgAmbientBags[collection.ID] = bag;
        }

        if (bag.Count == 0)
        {
            foreach (var file in collection.PickFiles)
                bag.Add(file.ToString());
            _random.Shuffle(bag);
        }

        // Never the track that just played, even from another pool that shares it.
        if (bag.Count > 1 && bag[^1] == _wgAmbientLast)
            (bag[0], bag[^1]) = (bag[^1], bag[0]);

        return bag[^1];
    }
}
