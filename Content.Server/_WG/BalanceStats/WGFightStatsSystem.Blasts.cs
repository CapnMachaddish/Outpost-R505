using Content.Server.Explosion.Components;
using Content.Server._Mono.FireControl;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.StepTrigger.Components;

namespace Content.Server._WG.BalanceStats;

// Explosions. A blast deals its damage after its grenade or shell is gone and names nobody, so what it came from is read
// when it is queued.
public sealed partial class WGFightStatsSystem
{
    private EntityQuery<DamageableComponent> _damageables;

    /// <summary>What each entity that exploded lately was, by entity. The older half is dropped every sweep.</summary>
    private Dictionary<EntityUid, Shot?> _blasts = new();
    private Dictionary<EntityUid, Shot?> _oldBlasts = new();

    /// <summary>The creature a blast is hitting now, and its damage before.</summary>
    private EntityUid? _blastTarget;
    private DamageableComponent? _blastDamage;
    private FixedPoint2 _blastBefore;
    private FixedPoint2? _blastDealt;

    /// <summary>Remembers what an exploding entity is and whose, before it is deleted.</summary>
    public void BlastFrom(EntityUid uid, EntityUid? user)
    {
        if (Active)
            _blasts[uid] = ReadBlast(uid, user);
    }

    private Shot? ReadBlast(EntityUid uid, EntityUid? user)
    {
        var self = IdOf(uid) ?? string.Empty;
        if (_projectiles.TryComp(uid, out var projectile))
        {
            if (projectile.Weapon is { } gun && IdOf(gun) is { } weapon)
            {
                var kind = HasComp<FireControllableComponent>(gun) ? WGFightKind.ShipGun : WGFightKind.Explosion;
                return Describe(weapon, self, kind, projectile.Shooter);
            }

            return Describe(self, string.Empty, WGFightKind.Explosion, projectile.Shooter);
        }

        if (_thrown.TryComp(uid, out var thrown) && thrown.Thrower is { } thrower)
            user = thrower;
        // These name whoever set them off, who is usually the victim.
        else if (HasComp<StepTriggerComponent>(uid) || HasComp<TriggerOnProximityComponent>(uid) || HasComp<TriggerOnCollideComponent>(uid))
            user = null;
        else if (user == null && _mobs.HasComp(uid))
            user = uid;

        return Describe(self, string.Empty, WGFightKind.Explosion, user);
    }

    /// <summary>Notes a creature's damage before a blast reaches it.</summary>
    public void BeginBlast(EntityUid target)
    {
        _blastTarget = null;
        if (!Active || !_mobs.HasComp(target) || !_damageables.TryComp(target, out var damageable))
            return;

        _blastTarget = target;
        _blastDamage = damageable;
        _blastBefore = damageable.TotalDamage;
        _blastDealt = null;
    }

    /// <summary>Reads what the blast did, before it tears limbs off and their damage goes with them.</summary>
    public void MarkBlast(EntityUid target)
    {
        if (_blastTarget == target)
            _blastDealt ??= _blastDamage!.TotalDamage - _blastBefore;
    }

    /// <summary>Counts what the blast did. One without a cause, such as staff's or an asteroid's, isn't counted.</summary>
    public void EndBlast(EntityUid target, EntityUid? cause)
    {
        if (_blastTarget != target)
            return;

        MarkBlast(target);
        var damage = _blastDealt!.Value.Float();
        _blastTarget = null;
        _blastDamage = null;
        if (damage <= 0f || cause is not { } from || !TryLedger(target, out var ledger) || IsCorpse(target, ledger))
            return;

        if (!_blasts.TryGetValue(from, out var known) && !_oldBlasts.TryGetValue(from, out known))
            known = Deleted(from) ? null : ReadBlast(from, null);

        var now = _timing.CurTime;
        if (known is { } shot && FindRow(target, ledger, shot, now) is { } row)
            Count(ledger, row, damage, now);
    }

    private void SweepBlasts()
    {
        (_oldBlasts, _blasts) = (_blasts, _oldBlasts);
        _blasts.Clear();
    }
}
