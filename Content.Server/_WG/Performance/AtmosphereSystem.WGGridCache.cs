using Content.Server._WG.ColdStorage;
using Content.Server.Atmos.Components;
using Content.Shared._WG.Performance;
using Content.Shared.Atmos.Components;
using Robust.Shared.Map.Components;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class AtmosphereSystem
{
    /// <summary>A full rebuild this often catches an atmosphere whose parts arrived in an unusual order.</summary>
    private static readonly TimeSpan WGGridCacheRebuild = TimeSpan.FromSeconds(5);

    [Dependency] private WGGridStasisSystem _wgStasis = default!;

    private readonly List<Entity<GridAtmosphereComponent, GasTileOverlayComponent, MapGridComponent, TransformComponent>> _wgAtmospheres = new();
    private bool _wgAtmospheresDirty = true;
    private TimeSpan _wgNextAtmospheresRebuild;

    /// <summary>Grid steps between two looks at the clock. A step with much to do looks at it by itself as well.</summary>
    private const int WGStepsPerLagCheck = 32;

    /// <summary>Marks the grid atmosphere list for a rebuild before the next run.</summary>
    private void WGAtmospheresChanged() => _wgAtmospheresDirty = true;

    private void WGInitializeGridCache()
    {
        SubscribeLocalEvent<GridAtmosphereComponent, EntityUnpausedEvent>(OnWGGridUnpaused);
        Subs.CVar(_cfg, WGPerformanceCVars.UnattendedAtmosSlowdown, value => _wgUnattendedSlowdown = value, true);
        Subs.CVar(_cfg, WGPerformanceCVars.IdleAtmosDevicesRest, value => WGIdleDevicesRest = value, true);
        SubscribeLocalEvent<GridAtmosphereComponent, WGGridStasisChangedEvent>(OnWGGridStasisChanged);
    }

    private void OnWGGridUnpaused(Entity<GridAtmosphereComponent> ent, ref EntityUnpausedEvent args) => WGAtmospheresChanged();

    /// <summary>Marks the list stale; a grid entering stasis also leaves a run carried over from a tick out of budget.</summary>
    private void OnWGGridStasisChanged(Entity<GridAtmosphereComponent> ent, ref WGGridStasisChangedEvent args)
    {
        WGAtmospheresChanged();
        if (!args.InStasis)
            return;

        for (var i = _currentRunAtmosphere.Count - 1; i >= 0; i--)
        {
            if (_currentRunAtmosphere[i].Owner != ent.Owner)
                continue;

            _currentRunAtmosphere.RemoveAt(i);
            if (_currentRunAtmosphereIndex > i)
                _currentRunAtmosphereIndex--;
        }
    }

    /// <summary>
    /// Fills a new run with every grid atmosphere, walking the entities only after one was added or removed. Like the
    /// query it replaces, it leaves paused grids out, so unpausing one marks it stale; a grid in stasis is left out too,
    /// and entering or leaving it marks the list stale.
    /// </summary>
    private void WGQueueRunAtmospheres()
    {
        var now = _gameTiming.RealTime;
        if (_wgAtmospheresDirty || now >= _wgNextAtmospheresRebuild)
        {
            _wgAtmospheres.Clear();
            var query = EntityQueryEnumerator<GridAtmosphereComponent, GasTileOverlayComponent, MapGridComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var atmos, out var overlay, out var grid, out var xform))
            {
                if (_wgStasis.IsAsleep(uid))
                    continue;

                _wgAtmospheres.Add((uid, atmos, overlay, grid, xform));
            }

            _wgAtmospheresDirty = false;
            _wgNextAtmospheresRebuild = now + WGGridCacheRebuild;
        }

        _currentRunAtmosphere.AddRange(_wgAtmospheres);
    }

    /// <summary>
    /// Whether an entry holds a component that was removed, such as a gas overlay swapped for a new one. Asked of a grid
    /// only when its step is due; the list is then built again for the next run.
    /// </summary>
    private bool WGCachedComponentGone(
        Entity<GridAtmosphereComponent, GasTileOverlayComponent, MapGridComponent, TransformComponent> ent)
    {
        if (ent.Comp2.LifeStage <= ComponentLifeStage.Running
            && ent.Comp3.LifeStage <= ComponentLifeStage.Running
            && ent.Comp4.LifeStage <= ComponentLifeStage.Running)
            return false;

        WGAtmospheresChanged();
        return true;
    }
}
