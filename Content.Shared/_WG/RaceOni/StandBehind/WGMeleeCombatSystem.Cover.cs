using System.Numerics;
using Content.Shared._WG.RaceOni.StandBehind;
using Content.Shared.Humanoid;
using Content.Shared.Popups;

namespace Content.Shared._WG.MeleeCombat;

/// <summary>A guard that covers whoever stands behind it. It pays the same price as for a blow on its own holder.</summary>
public sealed partial class WGMeleeCombatSystem
{
    private readonly HashSet<Entity<WGGuardianComponent>> _guardians = new();
    private readonly HashSet<Entity<HumanoidAppearanceComponent>> _behind = new();

    /// <summary>
    /// Has the guard of someone standing in front of <paramref name="target"/> stop a blow, from that guard's stamina.
    /// Only reached when the target's own guard doesn't meet it, so nobody is covered twice. If the guard gives way, both
    /// are left open and the blow lands.
    /// </summary>
    private bool TryCover(EntityUid attacker, EntityUid target, EntityUid weapon, WGMeleeModePrototype mode, float damage, bool heavy)
    {
        if (FindGuardian(attacker, target) is not { } guardian || !TryComp<WGMeleeCombatantComponent>(guardian, out var combatant))
            return false;

        var defense = HeldWeapon(guardian);
        var cost = AlreadyPaid(guardian, attacker)
            ? 0f
            : GuardCost(attacker, weapon, guardian, defense, mode, damage, heavy, deflect: false);
        if (HoldGuard(attacker, weapon, (guardian.Owner, combatant), defense, cost))
            return true;

        Expose(target, null, Seconds(guardian, defense, WGMeleeStat.GuardBreakTime));
        return false;
    }

    /// <summary>
    /// Whether this guard already paid for this attacker's swing: one sweep can reach both its holder and the one behind,
    /// and costs it once.
    /// </summary>
    private bool AlreadyPaid(EntityUid guardian, EntityUid attacker)
    {
        return _net.IsServer && TryComp<WGGuardianComponent>(guardian, out var comp)
               && comp.PaidTick == _timing.CurTick && comp.PaidTo == attacker;
    }

    private void MarkPaid(EntityUid guardian, EntityUid attacker)
    {
        if (!_net.IsServer || !TryComp<WGGuardianComponent>(guardian, out var comp))
            return;

        comp.PaidTick = _timing.CurTick;
        comp.PaidTo = attacker;
    }

    /// <summary>The nearest guard that covers someone from this attacker, if any.</summary>
    private Entity<WGGuardianComponent>? FindGuardian(EntityUid attacker, EntityUid target)
    {
        _guardians.Clear();
        _lookup.GetEntitiesInRange(Transform(target).Coordinates, 2f, _guardians);
        Entity<WGGuardianComponent>? nearest = null;
        var best = float.MaxValue;
        foreach (var guardian in _guardians)
        {
            if (guardian.Owner == attacker || guardian.Owner == target || !Covers(guardian, attacker, target))
                continue;

            var distance = (_transform.GetWorldPosition(guardian) - _transform.GetWorldPosition(target)).LengthSquared();
            if (distance >= best)
                continue;

            best = distance;
            nearest = guardian;
        }

        return nearest;
    }

    /// <summary>
    /// Whether a guard is up, faces the attacker, and <paramref name="target"/> is the one person it covers: the nearest
    /// of those close behind it.
    /// </summary>
    public bool Covers(Entity<WGGuardianComponent> guardian, EntityUid attacker, EntityUid target)
    {
        if (!TryComp<WGMeleeCombatantComponent>(guardian, out var combatant) || !combatant.Guarding || IsExposed(guardian)
            || !Faces(guardian, attacker, Stat(guardian, HeldWeapon(guardian), WGMeleeStat.GuardArc)))
            return false;

        return Sheltered(guardian, attacker) == target;
    }

    /// <summary>Has two people who traded a blow or a shot not cover each other for a while. Safe to call for any two.</summary>
    public void RememberBlow(EntityUid attacker, EntityUid target)
    {
        if (attacker == target)
            return;

        if (TryComp<WGGuardianComponent>(attacker, out var guardian))
            AddFoe(guardian, target);

        if (TryComp(target, out guardian))
            AddFoe(guardian, attacker);
    }

    private void AddFoe(WGGuardianComponent guardian, EntityUid foe)
    {
        var now = _timing.CurTime;
        foreach (var (uid, until) in guardian.Foes)
        {
            if (now >= until)
                guardian.Foes.Remove(uid);
        }

        guardian.Foes[foe] = now + guardian.Grudge;
    }

    private bool IsFoe(WGGuardianComponent guardian, EntityUid uid)
    {
        return guardian.Foes.TryGetValue(uid, out var until) && _timing.CurTime < until;
    }

    /// <summary>The nearest person close behind a guard, other than the attacker and anyone they traded blows with. No animals.</summary>
    private EntityUid? Sheltered(Entity<WGGuardianComponent> guardian, EntityUid attacker)
    {
        var (position, rotation) = _transform.GetWorldPositionRotation(guardian);
        var back = -rotation.ToWorldVec();
        var edge = MathF.Cos(MathHelper.DegreesToRadians(guardian.Comp.RearArc) / 2f);
        _behind.Clear();
        _lookup.GetEntitiesInRange(Transform(guardian).Coordinates, guardian.Comp.Range + 0.5f, _behind);
        EntityUid? nearest = null;
        var best = guardian.Comp.Range;
        foreach (var other in _behind)
        {
            if (other.Owner == guardian.Owner || other.Owner == attacker || _mobState.IsDead(other) || IsFoe(guardian.Comp, other))
                continue;

            var offset = _transform.GetWorldPosition(other) - position;
            var distance = offset.Length();
            if (distance > best || distance > 0.01f && Vector2.Dot(back, offset / distance) < edge)
                continue;

            best = distance;
            nearest = other;
        }

        return nearest;
    }
}
