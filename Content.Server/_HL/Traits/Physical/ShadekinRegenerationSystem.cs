// WOLFGATE(Species): ported from HardLight (Shadekin traits)
using Content.Shared._HL.Traits.Physical;
using Content.Shared._Starlight;
using Content.Shared._Starlight.Shadekin;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Timing;

namespace Content.Server._HL.Traits.Physical;

/// <summary>
/// Applies passive per-type healing to shadekins with ShadekinRegenerationComponent, only in complete darkness.
/// Used for both the default shadekin base healing and the optional regen traits.
/// </summary>
public sealed partial class ShadekinRegenerationSystem : EntitySystem // WOLFGATE(Species): partial, for the wound mend
{
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var curTime = _timing.CurTime;
        var query = EntityQueryEnumerator<ShadekinRegenerationComponent, ShadekinComponent, DamageableComponent>();

        while (query.MoveNext(out var uid, out var regen, out var shadekin, out var damageable))
        {
            if (shadekin.CurrentState != ShadekinState.Dark)
                continue;

            if (regen.NextUpdate > curTime)
                continue;

            regen.NextUpdate = curTime + TimeSpan.FromSeconds(Math.Max(0.1f, regen.IntervalSeconds));

            // WOLFGATE(RaceShadekin): not the dead, not in a closed container, and nothing to do for a whole body
            if (_mobState.IsDead(uid) || !WgIsHurt(uid, damageable) || _wgShade.ShutIn(uid))
                continue;

            // WOLFGATE(RaceShadekin): each type of damage and its wounds share one amount, so nothing heals twice
            var critMult = _mobState.IsCritical(uid) ? regen.CritMultiplier : 1f;
            WgHeal(uid, regen, damageable, regen.HealPerSecond * regen.IntervalSeconds * critMult);
        }
    }
}
