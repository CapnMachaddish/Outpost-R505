using Content.Server.NPC.Components;
using Content.Shared._WG.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.NPC;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Keeps the extra cost numob paths pay per tile: for a place where allies died lately, and for ground that two
/// or more mobs are about to walk. The pathfinder reads it from its own threads.
/// </summary>
public sealed partial class MobPathCostSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobCoverSystem _cover = default!;

    private static readonly TimeSpan Refresh = TimeSpan.FromSeconds(1);
    private static readonly Dictionary<(EntityUid Grid, Vector2i Tile), float> Empty = new();

    // Swapped whole and never changed after, so path threads can read it without a lock.
    private volatile Dictionary<(EntityUid Grid, Vector2i Tile), float> _costs = Empty;
    private readonly Dictionary<(EntityUid Grid, Vector2i Tile), int> _walkers = new();
    private TimeSpan _next;
    private float _deathCost;
    private float _deathCap;
    private float _deathMemory;
    private float _crowdCost;
    private float _crowdCap;
    private int _crowdNodes;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        Subs.CVar(_cfg, NumobCVars.NumobPathDeathCost, value => _deathCost = value, true);
        Subs.CVar(_cfg, NumobCVars.NumobPathDeathCap, value => _deathCap = value, true);
        Subs.CVar(_cfg, NumobCVars.NumobPathDeathMemory, value => _deathMemory = value, true);
        Subs.CVar(_cfg, NumobCVars.NumobPathCrowdCost, value => _crowdCost = value, true);
        Subs.CVar(_cfg, NumobCVars.NumobPathCrowdCap, value => _crowdCap = value, true);
        Subs.CVar(_cfg, NumobCVars.NumobPathCrowdNodes, value => _crowdNodes = value, true);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _costs = Empty;
        _next = TimeSpan.Zero;
    }

    /// <summary>The extra cost of the tile. Safe to call from a path thread.</summary>
    public float GetCost(EntityUid grid, Vector2i tile)
    {
        var costs = _costs;
        return costs.Count == 0 ? 0f : costs.GetValueOrDefault((grid, tile));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + Refresh;
        var costs = new Dictionary<(EntityUid Grid, Vector2i Tile), float>();
        if (_crowdCost > 0f && _crowdNodes > 0)
        {
            _walkers.Clear();
            var query = EntityQueryEnumerator<ActiveNPCComponent, NumobComponent, NPCSteeringComponent>();
            while (query.MoveNext(out _, out _, out _, out var steering))
            {
                var left = _crowdNodes;
                foreach (var poly in steering.CurrentPath)
                {
                    if (left-- <= 0)
                        break;

                    var centre = poly.Box.Center;
                    var key = (poly.GraphUid, new Vector2i((int) MathF.Floor(centre.X), (int) MathF.Floor(centre.Y)));
                    _walkers[key] = _walkers.GetValueOrDefault(key) + 1;
                }
            }

            foreach (var (key, count) in _walkers)
            {
                if (count > 1)
                    costs[key] = MathF.Min(_crowdCap, _crowdCost * (count - 1));
            }
        }

        if (_deathCost > 0f && _deathMemory > 0f)
            _cover.AddDeathCosts(costs, _deathCost, _deathCap, TimeSpan.FromSeconds(_deathMemory));

        _costs = costs.Count == 0 ? Empty : costs;
    }
}
