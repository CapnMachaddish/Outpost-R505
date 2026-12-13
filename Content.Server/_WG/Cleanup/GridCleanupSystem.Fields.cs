using Content.Server._Mono.GridClaimer;
using Content.Server._WG.Performance;
using Content.Server.Worldgen.Systems.Debris;
using Content.Shared._WG.Cleanup;

namespace Content.Server._Mono.Cleanup;

/// <summary>
/// Leaves world chunks' asteroids and wrecks to their chunk, and deletes the grids cleanup does pick over several ticks.
/// </summary>
public sealed partial class GridCleanupSystem
{
    [Dependency] private DebrisFeaturePlacerSystem _wgDebris = default!;
    [Dependency] private WGGridDeleteSystem _wgGridDelete = default!;

    private bool _wgKeepFieldDebris;

    private void WGInitializeFields()
    {
        Subs.CVar(_cfg, WGCleanupCVars.KeepFieldDebris, value => _wgKeepFieldDebris = value, true);
    }

    /// <summary>
    /// Whether a world chunk owns this grid. The chunk queues it for deletion when it unloads. A chunk that loads with
    /// none of its debris left lays out a whole new field, so emptying loaded fields early turns into respawning them.
    /// </summary>
    private bool WGFieldDebris(EntityUid uid)
    {
        return _wgKeepFieldDebris && _wgDebris.GetDebrisOwner(uid) != null;
    }

    /// <summary>Whether someone has claimed this grid with a banner.</summary>
    private bool WGClaimed(EntityUid uid)
    {
        return TryComp<ClaimableGridComponent>(uid, out var claimable) && claimable.Claimed;
    }

    /// <summary>A hull leaves its map at once and its contents go under the grid deletion budget.</summary>
    protected override void WGDelete(EntityUid uid)
    {
        if (!_wgGridDelete.TryQueueDel(uid))
            QueueDel(uid);
    }
}
