using Content.Shared._WG.GroundCover;
using Content.Shared.Movement.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.GroundCover;

/// <summary>Snow slowdown and footsteps from the depths clients were sent, as each player's client has them.</summary>
public sealed partial class WGSnowSlowSystem : SharedWGSnowSlowSystem
{
    [Dependency] private WGGroundCoverSystem _cover = default!;
    [Dependency] private ISharedPlayerManager _player = default!;

    private EntityQuery<ActorComponent> _actorQuery;
    private EntityQuery<RelayInputMoverComponent> _relayQuery;

    public override void Initialize()
    {
        base.Initialize();
        _actorQuery = GetEntityQuery<ActorComponent>();
        _relayQuery = GetEntityQuery<RelayInputMoverComponent>();
    }

    protected override int SnowVersion => _cover.SentStamp;

    // Half a second between full scans; player mobs and what they drive are visited every tick, so walking stays predicted.
    protected override int ScanTicks => 15;

    protected override int AreaVersion(EntityUid grid, Vector2i tile) => _cover.SentVersionAround(grid, tile);

    protected override void GetUrgent(List<EntityUid> mobs)
    {
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { } mob)
                continue;

            mobs.Add(mob);
            if (_relayQuery.TryComp(mob, out var relay))
                mobs.Add(relay.RelayEntity);
        }
    }

    protected override bool HasSnow(EntityUid grid)
    {
        return HasComp<WGSnowCoverComponent>(grid);
    }

    protected override bool Tracks(EntityUid mob)
    {
        return true;
    }

    protected override int TileDepth(EntityUid mob, EntityUid grid, Vector2i tile)
    {
        return _cover.GetSentDepth(grid, tile, _actorQuery.TryComp(mob, out var actor) ? actor.PlayerSession : null);
    }
}
