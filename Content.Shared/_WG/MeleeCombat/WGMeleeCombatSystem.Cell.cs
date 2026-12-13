using Content.Shared.Weapons.Melee.Events;

namespace Content.Shared._WG.MeleeCombat;

// Swing costs for bodies that run on a cell instead of stamina.
public sealed partial class WGMeleeCombatSystem
{
    /// <summary>Whether a cell-powered body has the charge for this swing. Bodies without a cell always may.</summary>
    private bool CanSwingOnCell(EntityUid attacker, EntityUid weapon, AttackEvent attack)
    {
        // NPCs swing for free, as fighters' light swings do.
        if (!TryComp<WGMeleeCellPoweredComponent>(attacker, out var cell) || IsNpc(attacker))
            return true;

        var cost = CellSwingCost((attacker, cell), weapon, attack, 1);
        if (cost <= 0f)
            return true;

        var ev = new WGMeleeCellChargeEvent(cost * cell.ChargePerStamina, Pay: false);
        RaiseLocalEvent(attacker, ref ev);
        return ev.Allowed;
    }

    /// <summary>Takes a made swing's cost out of a cell-powered body's cell.</summary>
    private void PayCellSwing(EntityUid attacker, EntityUid weapon, AttackEvent attack, int swings)
    {
        if (!TryComp<WGMeleeCellPoweredComponent>(attacker, out var cell) || IsNpc(attacker))
            return;

        var cost = CellSwingCost((attacker, cell), weapon, attack, swings);
        if (attack is LightAttackEvent light && !HitsObject(light))
        {
            var now = _timing.CurTime;
            if (now >= cell.LightChainResetAt)
                cell.LightChain = 0;

            cell.LightChain += swings;
            cell.LightChainResetAt = now +
                TimeSpan.FromSeconds(1f / MathF.Max(_melee.GetAttackRate(weapon, attacker), 0.01f)) +
                Seconds(attacker, weapon, WGMeleeStat.LightChainGrace);
        }

        if (cost <= 0f)
            return;

        var ev = new WGMeleeCellChargeEvent(cost * cell.ChargePerStamina, Pay: true);
        RaiseLocalEvent(attacker, ref ev);
    }

    /// <summary>
    /// What a swing would cost a fighter's stamina: a heavy blow its heavy cost, a light one its light cost plus the
    /// chain's. Breaking walls and rocks is free, as it is for fighters.
    /// </summary>
    public float CellSwingCost(Entity<WGMeleeCellPoweredComponent> ent, EntityUid weapon, AttackEvent attack, int swings)
    {
        switch (attack)
        {
            case HeavyAttackEvent:
                return SwingCost(ent, weapon, WGMeleeStat.HeavyStaminaCost, heavy: true);
            case LightAttackEvent light when !HitsObject(light):
                var chain = _timing.CurTime < ent.Comp.LightChainResetAt ? ent.Comp.LightChain : 0;
                return (LightCost(ent, weapon) + chain * Stat(ent, weapon, WGMeleeStat.LightChainCost)) * swings;
            default:
                return 0f;
        }
    }
}
