using Content.Shared._Onyx.Wounds; // WOLFGATE(Performance)
using Content.Shared.Body.Systems; // WOLFGATE(Performance)
using Content.Shared.Damage.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared.FixedPoint;
using Robust.Shared.Timing;

namespace Content.Shared.Damage;

public sealed partial class PassiveDamageSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedBodySystem _body = default!; // WOLFGATE(Performance)

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PassiveDamageComponent, MapInitEvent>(OnPendingMapInit);
    }

    private void OnPendingMapInit(EntityUid uid, PassiveDamageComponent component, MapInitEvent args)
    {
        component.NextDamage = _timing.CurTime + TimeSpan.FromSeconds(1f);
    }

    // Every tick, attempt to damage entities
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // WOLFGATE(Performance): every third tick; WGSetNext keeps the pace of looking on every one
        if (_timing.CurTick.Value % 3 != 0)
            return;

        var curTime = _timing.CurTime;

        // Go through every entity with the component
        // WOLFGATE(Performance) START: the other components are looked up only once a second's turn comes
        // var query = EntityQueryEnumerator<PassiveDamageComponent, DamageableComponent, MobStateComponent>();
        // while (query.MoveNext(out var uid, out var comp, out var damage, out var mobState))
        var query = EntityQueryEnumerator<PassiveDamageComponent>();
        while (query.MoveNext(out var uid, out var comp))
        // WOLFGATE END
        {
            // Make sure they're up for a damage tick
            if (comp.NextDamage > curTime)
                continue;

            // WOLFGATE(Performance) START: most bodies' passive damage is emptied by Wolfmed and does nothing
            if (comp.Damage.Empty
                || !TryComp(uid, out DamageableComponent? damage)
                || !TryComp(uid, out MobStateComponent? mobState))
            {
                WGSetNext(comp, curTime);
                continue;
            }
            // WOLFGATE END

            if (comp.DamageCap != 0 && damage.TotalDamage >= comp.DamageCap)
                continue;

            // Set the next time they can take damage
            // comp.NextDamage = curTime + TimeSpan.FromSeconds(1f);
            WGSetNext(comp, curTime); // WOLFGATE(Performance)

            // WOLFGATE(Performance): healing has nothing to do on an unhurt body, unless its wounds or parts carry the damage
            if (damage.TotalDamage <= FixedPoint2.Zero && !comp.Damage.AnyPositive()
                && !HasComp<WoundHostComponent>(uid) && !_body.TakesLimbHits(uid))
                continue;

            // Damage them
            foreach (var allowedState in comp.AllowedStates)
            {
                if(allowedState == mobState.CurrentState)
                    _damageable.TryChangeDamage(uid, comp.Damage, true, false, damage,
                        originFlag: DamageableSystem.DamageOriginFlag.PassiveRecovery); // WOLFGATE(Wolfmed): passive recovery is tagged so the wound rules can tell it from a hit.
            }
        }
    }
}
