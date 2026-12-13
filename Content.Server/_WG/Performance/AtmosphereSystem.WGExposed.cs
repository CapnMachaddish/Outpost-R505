using Content.Server.Atmos.Components;
using Content.Shared._WG.Performance;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class AtmosphereSystem
{
    private readonly WGTickBuckets _wgExposed = new();

    /// <summary>Exposed since the last tick; held back so a spawn can't change the list being walked.</summary>
    private readonly List<EntityUid> _wgNewlyExposed = new();

    private void WGInitializeExposed()
    {
        SubscribeLocalEvent<AtmosExposedComponent, ComponentStartup>(OnWGExposedStartup);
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
