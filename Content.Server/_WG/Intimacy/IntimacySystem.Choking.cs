using Content.Server.Body.Components;
using Content.Shared._Shitmed.Body.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Intimacy;

public sealed partial class IntimacySystem
{
    [Dependency] private DamageableSystem _damageable = default!;

    private static readonly ProtoId<DamageTypePrototype> Asphyxiation = "Asphyxiation";

    /// <summary>Choking adds nothing past this much Asphyxiation, well short of critical on its own.</summary>
    private static readonly FixedPoint2 ChokeLimit = 50;

    /// <summary>Deal one beat of airloss to a breathing body. Without an origin it doesn't count as a hit.</summary>
    private void Choke(EntityUid uid, float airloss)
    {
        if (airloss <= 0 || !HasComp<RespiratorComponent>(uid) || HasComp<BreathingImmunityComponent>(uid)
            || !TryComp<DamageableComponent>(uid, out var damageable))
            return;

        var room = ChokeLimit - damageable.Damage.DamageDict.GetValueOrDefault(Asphyxiation);
        if (room <= FixedPoint2.Zero)
            return;

        var damage = new DamageSpecifier();
        damage.DamageDict[Asphyxiation] = FixedPoint2.Min(room, FixedPoint2.New(airloss));
        _damageable.TryChangeDamage(uid, damage, ignoreResistances: true, interruptsDoAfters: false);
    }
}
