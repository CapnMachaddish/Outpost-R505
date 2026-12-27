using Content.Server.Atmos.Components;
using Content.Server._WG.Dormancy;
using Content.Shared._WG.Performance;
using Content.Shared.Mobs.Components;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class AtmosphereSystem
{
    [Dependency] private WGDormancySystem _wgDormancy = default!;

    private readonly WGTickBuckets _wgExposed = new();
    private EntityQuery<MobStateComponent> _wgMobQuery;
    private bool _wgSleepersKeepHeat;

    /// <summary>Exposed since the last tick; held back so a spawn can't change the list being walked.</summary>
    private readonly List<EntityUid> _wgNewlyExposed = new();

    private void WGInitializeExposed()
    {
        SubscribeLocalEvent<AtmosExposedComponent, ComponentStartup>(OnWGExposedStartup);
        Subs.CVar(_cfg, WGPerformanceCVars.SleepingBodiesKeepHeat, value => _wgSleepersKeepHeat = value, true);
        _wgMobQuery = GetEntityQuery<MobStateComponent>();
    }

    /// <summary>Whether the air leaves this body alone, as all its other upkeep does while no player is near.</summary>
    private bool WGKeepsHeat(EntityUid uid)
    {
        return _wgSleepersKeepHeat && _wgMobQuery.HasComp(uid) && _wgDormancy.BodySleeps(uid);
    }

    private void OnWGExposedStartup(Entity<AtmosExposedComponent> ent, ref ComponentStartup args)
    {
        _wgNewlyExposed.Add(ent);
    }

    /// <summary>The entities whose second of exposure falls on this tick.</summary>
    private List<EntityUid> WGExposedDue()
    {
        if (_wgExposed.Begin(_gameTiming.CurTick, WGTickSpread.Period(_gameTiming, ExposedUpdateDelay)))
        {
            var query = EntityQueryEnumerator<AtmosExposedComponent>();
            while (query.MoveNext(out var uid, out _))
            {
                _wgExposed.Add(uid);
            }
        }
        else
        {
            foreach (var uid in _wgNewlyExposed)
            {
                _wgExposed.Add(uid);
            }
        }

        _wgNewlyExposed.Clear();
        return _wgExposed.Due;
    }
}
