using System.Linq;
using System.Numerics;
using Content.Server._WG.RoundSetup;
using Content.Server._WG.Shards;
using Content.Server._WG.Wolfden.Homes;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Shared._WG.Shards;
using Content.Shared._WG.Wolfden;
using Content.Shared.Buckle.Components;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Random;

namespace Content.Server._WG.Wolfden.Server;

/// <summary>
/// The round of the Wolfden server. Somebody who is new wakes up by the stone. Whoever has a home already wakes up somewhere in
/// the hub, in a bed or on a bench. Nobody is let in before there is a hub to wake up in.
/// </summary>
public sealed partial class WGDenRuleSystem : GameRuleSystem<WGDenRuleComponent>
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGDenHomeSystem _homes = default!;
    [Dependency] private WGDenSystem _den = default!;
    [Dependency] private WGRoundSetupSystem _setup = default!;
    [Dependency] private WGShardSystem _shards = default!;

    /// <summary>Tiles from the stone at which the new wake up.</summary>
    private const int Nearest = 2;
    private const int Farthest = 6;
    private const int Tries = 40;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawned);
        SubscribeLocalEvent<WGDenHubReadyEvent>(OnHubReady);
        SubscribeLocalEvent<WGShardStateChangedEvent>(OnShard);
    }

    protected override void Added(EntityUid uid, WGDenRuleComponent component, GameRuleComponent gameRule, GameRuleAddedEvent args)
    {
        base.Added(uid, component, gameRule, args);
        if (!_cfg.GetCVar(WGShardCVars.Enabled) || !_cfg.GetCVar(WGDenCVars.Enabled))
        {
            Log.Warning($"Wolfden needs {WGShardCVars.Enabled.Name} and {WGDenCVars.Enabled.Name}. Without them nobody wakes up in a hub.");
            return;
        }

        _shards.SpawnsWait = _den.HubMap == null;
    }

    protected override void Ended(EntityUid uid, WGDenRuleComponent component, GameRuleComponent gameRule, GameRuleEndedEvent args)
    {
        base.Ended(uid, component, gameRule, args);
        _shards.SpawnsWait = false;
    }

    private void OnHubReady(ref WGDenHubReadyEvent args) => _shards.SpawnsWait = false;

    /// <summary>Nobody can wake up in a hub that is being saved either. That takes a moment, every few minutes.</summary>
    private void OnShard(ref WGShardStateChangedEvent args)
    {
        if (args.Shard.Kind == WGDenSystem.HubKind && IsActive())
            _shards.SpawnsWait = _den.HubMap == null;
    }

    private bool IsActive() => QueryActiveRules().MoveNext(out _, out _, out _, out _);

    private void OnSpawned(PlayerSpawnCompleteEvent args)
    {
        // The crew of a scenario belongs on its ship.
        if (!IsActive() || _setup.IsSpawning(args.Player))
            return;

        if (WakeSpot(args.Player.UserId) is { } place)
            _transform.SetCoordinates(args.Mob, place);
        else
            Log.Error($"{args.Player} has no hub to wake up in.");
    }

    /// <summary>Where a player wakes up in the hub, or null while there is none.</summary>
    public EntityCoordinates? WakeSpot(NetUserId user)
    {
        if (_den.HubMap is not { } hub)
            return null;

        return (_homes.HomeOf(user) == null ? ByTheStone(hub) : InTown(hub)) ?? _den.ArrivalIn(hub);
    }

    private EntityCoordinates? ByTheStone(EntityUid hub)
    {
        for (var i = 0; i < Tries; i++)
        {
            var angle = _random.NextFloat() * MathF.PI * 2;
            var tile = (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * _random.NextFloat(Nearest, Farthest)).Floored();
            if (!_turf.IsTileBlocked(hub, tile, CollisionGroup.MobMask))
                return new EntityCoordinates(hub, tile + new Vector2(0.5f, 0.5f));
        }

        return null;
    }

    /// <summary>A bed, a chair or a bench that nobody is in.</summary>
    private EntityCoordinates? InTown(EntityUid hub)
    {
        var free = new List<EntityCoordinates>();
        var query = EntityQueryEnumerator<StrapComponent, TransformComponent>();
        while (query.MoveNext(out _, out var strap, out var xform))
        {
            if (xform.ParentUid == hub && strap.BuckledEntities.Count == 0)
                free.Add(xform.Coordinates);
        }

        return free.Count > 0 ? _random.Pick(free) : null;
    }
}
