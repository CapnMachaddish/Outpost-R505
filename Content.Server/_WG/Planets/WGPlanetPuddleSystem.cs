using System.Numerics;
using Content.Server._WG.Dormancy;
using Content.Server._WG.PlanetPois;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Parallax;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Planets;
using Content.Shared.Fluids.Components;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Planets;

/// <summary>
/// Deletes puddles on bare planet ground once nobody has been near, or watching, for a while. Blood and slime spilled out in the wild
/// never dry and no janitor comes, so they only add up, two entities each.
/// </summary>
public sealed partial class WGPlanetPuddleSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private BiomeSystem _biomes = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private WGDormancySystem _dormancy = default!;

    private static readonly TimeSpan PassEvery = TimeSpan.FromSeconds(30);

    /// <summary>Most puddles deleted in one pass.</summary>
    public const int PerPass = 64;

    /// <summary>When each wild puddle was last seen with someone near it.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _idleSince = new();
    private readonly List<EntityUid> _stale = new();
    private readonly List<EntityUid> _due = new();

    /// <summary>Per planet, the chunks near anyone there or watching through a camera or an AI's eye, for one pass.</summary>
    private readonly HashSet<(EntityUid Network, Vector2i Chunk)> _watched = new();
    private readonly HashSet<(EntityUid Network, Vector2i Chunk)> _viewerChunks = new();
    private readonly HashSet<EntityUid> _planets = new();
    private TimeSpan _nextPass;
    private float _retire;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, PlanetCVars.PuddleRetire, value => _retire = value, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextPass)
            return;

        _nextPass = now + PassEvery;
        Sweep();
    }

    /// <summary>One look over every puddle on planet ground.</summary>
    public void Sweep()
    {
        if (_retire <= 0f)
        {
            _idleSince.Clear();
            return;
        }

        var now = _timing.CurTime;
        _due.Clear();
        _stale.Clear();
        _watched.Clear();
        _viewerChunks.Clear();
        _planets.Clear();

        // Paused ones too: a sleeping site region pauses what lies in it.
        var query = AllEntityQuery<PuddleComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            var ground = xform.ParentUid;
            if (ground != xform.MapUid || !HasComp<WGPlanetLayerComponent>(ground) || !TryComp<MapGridComponent>(ground, out var grid))
                continue;

            if (IsWatched(ground, xform.LocalPosition))
            {
                _idleSince.Remove(uid);
                continue;
            }

            if (!_idleSince.TryGetValue(uid, out var since))
            {
                _idleSince[uid] = now;
                continue;
            }

            if (_due.Count < PerPass
                && (now - since).TotalSeconds >= _retire
                && IsWild(uid, ground, _map.LocalToTile(ground, grid, xform.Coordinates)))
                _due.Add(uid);
        }

        foreach (var uid in _idleSince.Keys)
        {
            if (TerminatingOrDeleted(uid))
                _stale.Add(uid);
        }

        foreach (var uid in _due)
        {
            _stale.Add(uid);
            QueueDel(uid);
        }

        foreach (var uid in _stale)
        {
            _idleSince.Remove(uid);
        }

        if (_due.Count > 0)
            Log.Info($"Deleting {_due.Count} puddles on bare planet ground: nobody near for {_retire:0} s.");
    }

    /// <summary>Whether anyone is near a spot of a planet layer or watches it; always true on an orbit layer.</summary>
    // The chunks round each viewer are worked out once a pass, so a puddle costs one lookup however many people are on.
    private bool IsWatched(EntityUid ground, Vector2 position)
    {
        if (_dormancy.PlanetOf(ground) is not { } network)
            return true;

        if (_planets.Add(network))
        {
            var reach = (int) MathF.Ceiling(WGDormancySystem.Range / WGDormancySystem.ChunkSize);
            foreach (var viewer in _dormancy.Viewers(network))
            {
                var centre = ChunkOf(viewer);
                if (!_viewerChunks.Add((network, centre)))
                    continue;

                for (var x = -reach; x <= reach; x++)
                for (var y = -reach; y <= reach; y++)
                {
                    _watched.Add((network, centre + new Vector2i(x, y)));
                }
            }
        }

        return _watched.Contains((network, ChunkOf(position)));
    }

    private static Vector2i ChunkOf(Vector2 position)
    {
        return (position / WGDormancySystem.ChunkSize).Floored();
    }

    /// <summary>Whether a puddle is a spill on open ground: not the biome's own, not in a site and not beside a built floor.</summary>
    private bool IsWild(EntityUid uid, EntityUid ground, Vector2i tile)
    {
        if (TryComp<BiomeComponent>(ground, out var biome) && _biomes.WgIsBiomeSpawned((ground, biome), uid, tile))
            return false;

        if (_atmos.WgHasBuiltTile(ground, tile - Vector2i.One, tile + Vector2i.One))
            return false;

        if (!TryComp<WGPlanetPoiComponent>(ground, out var record))
            return true;

        foreach (var site in record.Sites)
        {
            if (tile.X >= site.Bounds.Left && tile.X < site.Bounds.Right && tile.Y >= site.Bounds.Bottom && tile.Y < site.Bounds.Top)
                return false;
        }

        return true;
    }
}
