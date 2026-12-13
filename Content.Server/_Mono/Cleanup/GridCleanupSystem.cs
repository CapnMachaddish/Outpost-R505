using Content.Server.Cargo.Systems;
using Content.Server.Power.Components;
using Content.Shared._Mono.CCVar;
using Content.Shared._WG.Cleanup; // WOLFGATE(Cleanup)
using Content.Shared.Power.Components;
using Content.Shared.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;

namespace Content.Server._Mono.Cleanup;

/// <summary>
/// This system cleans up small grid fragments that have less than a specified number of tiles after a delay.
/// </summary>
public sealed partial class GridCleanupSystem : BaseCleanupSystem<MapGridComponent>
{
    [Dependency] private CleanupHelperSystem _cleanup = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private SharedMapSystem _map = default!;

    private float _maxDistance;
    private float _maxValue;
    private int _aggressiveTiles;
    private TimeSpan _duration;

    private HashSet<Entity<ApcComponent>> _apcList = new();

    private EntityQuery<BatteryComponent> _batteryQuery;
    private EntityQuery<CleanupImmuneComponent> _immuneQuery;

    public override void Initialize()
    {
        base.Initialize();

        _batteryQuery = GetEntityQuery<BatteryComponent>();
        _immuneQuery = GetEntityQuery<CleanupImmuneComponent>();

        Subs.CVar(_cfg, MonoCVars.GridCleanupDistance, val => _maxDistance = val, true);
        Subs.CVar(_cfg, MonoCVars.GridCleanupMaxValue, val => _maxValue = val, true);
        Subs.CVar(_cfg, MonoCVars.GridCleanupDuration, val => _duration = WGDuration(val), true); // WOLFGATE(Cleanup): a duration that isn't a number never ends, where it left the old one running
        Subs.CVar(_cfg, MonoCVars.GridCleanupAggressiveTiles, val => _aggressiveTiles = val, true);
        Subs.CVar(_cfg, WGCleanupCVars.OwnedShipDuration, val => _wgOwnedWait = WGDuration(val), true); // WOLFGATE(Cleanup): an owned ship's own wait
        WGSubscribeInterval(WGCleanupCVars.GridInterval); // WOLFGATE(Cleanup): the hard-coded 300 s as a cvar
        WGInitializeFields(); // WOLFGATE(Cleanup): world chunks' debris is left to its chunk
    }

    protected override bool ShouldEntityCleanup(EntityUid uid)
    {
        var xform = Transform(uid);
        // if we somehow lost it
        if (!TryComp<MapGridComponent>(uid, out var grid) || !TryComp<PhysicsComponent>(uid, out var body))
            return false;

        if (WGFieldDebris(uid)) // WOLFGATE(Cleanup): a world chunk's asteroid or wreck goes when its chunk unloads
            return false;

        var parent = xform.ParentUid;

        var state = EnsureComp<GridCleanupGridComponent>(uid);

        var tiles = body.FixturesMass / ShuttleSystem.TileDensityMultiplier;
        var scale = MathF.Min(tiles / _aggressiveTiles, 1f);

        if (HasComp<MapComponent>(uid) // if we're a planetmap ignore
            || HasComp<MapGridComponent>(parent) // do not delete anything on planetmaps either
            || _immuneQuery.HasComp(uid)
            || WGClaimed(uid) // WOLFGATE(Cleanup): a banner keeps its grid, as the guidebook says
            || _duration == WGNever // WOLFGATE(Cleanup): a wait that never ends
            || !(scale > 0f) // WOLFGATE(Cleanup): no tiles or a negative tile cvar would divide the timer step by zero or run it backwards
            || !state.IgnoreIFF && TryComp<IFFComponent>(uid, out var iff) && (iff.Flags & IFFFlags.HideLabel) == 0 // delete only if IFF off
            || _cleanup.HasNearbyPlayers(xform.Coordinates, state.DistanceOverride ?? _maxDistance * scale * scale) // square it
            || !state.IgnorePowered && HasPoweredAPC((uid, xform)) // don't delete if it has powered APCs
            || !state.IgnorePrice && !(_pricing.AppraiseGrid(uid) <= _maxValue)) // expensive to run, put last // WOLFGATE(Cleanup): a max value that isn't a number keeps the grid
        {
            state.CleanupAccumulator = TimeSpan.FromSeconds(0);
            state.WGKeptFor = TimeSpan.Zero; // WOLFGATE(Cleanup): nothing to keep it from
            return false;
        }
        // WOLFGATE(Cleanup) START: a deeded ship is kept, its timer held at zero, while an owner is in the round
        else if (WGOwnerKeeps((uid, state), WGStep(state.CleanupAcceleration, scale)))
        {
            return false;
        }
        // WOLFGATE END
        // WOLFGATE(Cleanup) START: an owned ship waits its own time on the clock
        else if (WGOwnedShipWait((uid, state), WGStep(state.CleanupAcceleration, scale), out var due))
        {
            return due;
        }
        // WOLFGATE END
        // see if we should update timer or just be deleted
        else if (state.CleanupAccumulator < _duration)
        {
            state.CleanupAccumulator += WGStep(state.CleanupAcceleration, scale); // WOLFGATE(Cleanup): by the interval this pass started with, without overflowing
            return false;
        }

        return true;
    }

    bool HasPoweredAPC(Entity<TransformComponent> grid)
    {
        _apcList.Clear();
        var worldAABB = _lookup.GetWorldAABB(grid, grid.Comp);

        _lookup.GetEntitiesIntersecting<ApcComponent>(grid.Comp.MapID, worldAABB, _apcList);

        foreach (var apc in _apcList)
        {
            // charge check should ideally be a comparision to 0f but i don't trust that
            if (_batteryQuery.TryComp(apc, out var battery)
                && battery.CurrentCharge > battery.MaxCharge * 0.01f
                && apc.Comp.MainBreakerEnabled // if it's disabled consider it depowered
            )
                return true;
        }
        return false;
    }
}
