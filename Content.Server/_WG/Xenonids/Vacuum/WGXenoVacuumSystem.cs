using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Xenonids.Movement;
using Content.Shared.Alert;
using Content.Shared.Atmos;
using Content.Shared.Damage;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._WG.Xenonids.Vacuum;

/// <summary>Deals <see cref="WGXenoVacuumComponent"/> damage once a second to xenos in low pressure.</summary>
public sealed partial class WGXenoVacuumSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private SharedContainerSystem _container = default!;

    private TimeSpan _nextTick;

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        if (now < _nextTick)
            return;

        _nextTick = now + TimeSpan.FromSeconds(1);

        var query = EntityQueryEnumerator<WGXenoVacuumComponent, DamageableComponent>();
        while (query.MoveNext(out var uid, out var vacuum, out var damageable))
        {
            if (!InVacuum(uid) || _mobState.IsDead(uid))
            {
                if (vacuum.ExposedSince != null)
                {
                    vacuum.ExposedSince = null;
                    _alerts.ClearAlert(uid, vacuum.Alert);
                }

                continue;
            }

            vacuum.ExposedSince ??= now;
            _alerts.ShowAlert(uid, vacuum.Alert, 2);

            if (now - vacuum.ExposedSince < vacuum.Grace
                || !_thresholds.TryGetIncapThreshold(uid, out var threshold))
                continue;

            var perSecond = threshold.Value.Float() / (float) vacuum.TimeToCritical.TotalSeconds;
            _damage.TryChangeDamage(uid, vacuum.Damage * perSecond, true, false, damageable, canSever: false);
        }
    }

    private bool InVacuum(EntityUid uid)
    {
        if (_container.IsEntityInContainer(uid))
            return false;

        var pressure = _atmos.GetContainingMixture(uid)?.Pressure ?? 0f;
        return pressure <= Atmospherics.HazardLowPressure;
    }
}
