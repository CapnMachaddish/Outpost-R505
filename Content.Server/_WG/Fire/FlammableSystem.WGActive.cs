using Content.Shared.Atmos.Components;
using Prometheus;
using Robust.Shared.Configuration;

namespace Content.Server.Atmos.EntitySystems;

/// <summary>Server cvars for the fire update.</summary>
[CVarDefs]
public sealed class WGFlammableCVars
{
    /// <summary>
    /// Whether the fire update looks only at what is burning, wet or resisting. Off sweeps every flammable entity in the
    /// world, as upstream does.
    /// </summary>
    public static readonly CVarDef<bool> TrackActive =
        CVarDef.Create("wg.flammable.track_active", true, CVar.SERVERONLY);
}

/// <summary>
/// Keeps the flammable entities with something to update: burning, wet or resisting. The rest, nearly all of them, have
/// only an alert to clear that is already clear.
/// </summary>
// Set fire stacks and fire through this system's methods; a field written directly isn't seen until the next Ignite.
public sealed partial class FlammableSystem
{
    private static readonly Gauge WgActiveGauge = Metrics.CreateGauge(
        "wg_flammable_active",
        "Flammable entities burning, wet or resisting");

    [Dependency] private IConfigurationManager _wgCfg = default!;

    private readonly HashSet<EntityUid> _wgActive = new();
    private EntityQuery<FlammableComponent> _wgFlammableQuery;
    private bool _wgTrackActive;

    /// <summary>Whether the fire update is looking at this entity.</summary>
    public bool WgIsActive(EntityUid uid) => _wgActive.Contains(uid);

    /// <summary>Active candidates for fire searches, or null when the full sweep is enabled.</summary>
    internal IReadOnlySet<EntityUid>? WgActiveFlammables => _wgTrackActive ? _wgActive : null;

    private void WgInitializeActive()
    {
        _wgFlammableQuery = GetEntityQuery<FlammableComponent>();
        SubscribeLocalEvent<FlammableComponent, ComponentInit>(WgOnInit);
        Subs.CVar(_wgCfg, WGFlammableCVars.TrackActive, WgSetTracking, true);
    }

    private void WgOnInit(Entity<FlammableComponent> ent, ref ComponentInit args)
    {
        // A tile fire spawns alight, and a saved ship may hold something still burning.
        WgTrack(ent, ent.Comp);
    }

    private void WgSetTracking(bool track)
    {
        _wgTrackActive = track;
        _wgActive.Clear();

        var query = AllEntityQuery<FlammableComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (track)
                WgTrack(uid, comp);
            else
                WgCatchUp(comp);
        }
    }

    private static bool WgNeedsUpdate(FlammableComponent comp)
    {
        return comp.OnFire || comp.FireStacks < 0 || comp.Resisting;
    }

    /// <summary>Has the fire update look at an entity from now on, if it has anything to update.</summary>
    private void WgTrack(EntityUid uid, FlammableComponent comp)
    {
        if (_wgTrackActive && WgNeedsUpdate(comp) && _wgActive.Add(uid))
            WgCatchUp(comp);
    }

    /// <summary>Moves an entity's next update past now, on the same beat, so one left alone doesn't run every update it missed.</summary>
    private void WgCatchUp(FlammableComponent comp)
    {
        var behind = _timing.CurTime - comp.NextUpdate;
        if (behind > TimeSpan.Zero)
            comp.NextUpdate += UpdateTime * (behind.Ticks / UpdateTime.Ticks + 1);
    }

    /// <summary>Collects what is due. One with nothing left to update is due once more, to clear its alert, then dropped.</summary>
    private void WgCollectDue(TimeSpan now)
    {
        foreach (var uid in _wgActive)
        {
            if (!_wgFlammableQuery.TryComp(uid, out var comp))
            {
                _wgActive.Remove(uid);
                continue;
            }

            if (now < comp.NextUpdate || Paused(uid))
                continue;

            _wgDueFlammables.Add((uid, comp));
            if (!WgNeedsUpdate(comp))
                _wgActive.Remove(uid);
        }

        WgActiveGauge.Set(_wgActive.Count);
    }
}
