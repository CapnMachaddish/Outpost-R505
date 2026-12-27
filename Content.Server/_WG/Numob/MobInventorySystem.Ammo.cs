using Content.Shared.Weapons.Ranged.Events;

namespace Content.Server._WG.Numob;

public sealed partial class MobInventorySystem
{
    private static readonly TimeSpan ReserveInterval = TimeSpan.FromSeconds(1);

    private readonly List<EntityUid> _spares = new();

    /// <summary>
    /// How much ammo the mob has left for its held gun, counted at most once a second. A change makes the mob plan
    /// again, and a worse state barks.
    /// </summary>
    public MobAmmoState GetAmmoState(EntityUid uid)
    {
        if (!TryComp<MobInventoryComponent>(uid, out var comp))
            return MobAmmoState.Plenty;

        var now = _timing.CurTime;
        if (now < comp.NextReserveCheck)
            return comp.AmmoState;

        comp.NextReserveCheck = now + ReserveInterval;
        var state = CountReserve((uid, comp));
        if (state == comp.AmmoState)
            return state;

        var worse = state > comp.AmmoState;
        comp.AmmoState = state;
        if (TryComp<MobSensesComponent>(uid, out var senses))
            senses.Rethink = true;

        if (worse && state is MobAmmoState.Low or MobAmmoState.Last)
            _bark.TryBark(uid, MobBarkKind.LowAmmo);
        else if (worse && state == MobAmmoState.Dry)
            _bark.TryBark(uid, MobBarkKind.Dry);

        return state;
    }

    /// <summary>Rounds in the held gun plus the rounds the mob carries for it, as of the last count.</summary>
    public int GetReserve(EntityUid uid)
    {
        GetAmmoState(uid);
        return CompOrNull<MobInventoryComponent>(uid)?.Reserve ?? 0;
    }

    /// <summary>Counts the rounds in the gun and on the mob, and rates them against the most it has had.</summary>
    private MobAmmoState CountReserve(Entity<MobInventoryComponent> ent)
    {
        var comp = ent.Comp;
        if (!TryGetHeldGun(ent, out var gun) || Recharges(gun))
        {
            comp.Reserve = 0;
            comp.MostReserve = 0;
            return MobAmmoState.Plenty;
        }

        var reserve = GetAmmo(gun);
        if (TryGetAmmoWhitelist(gun, out var whitelist, out _) && TryComp<MobItemUseComponent>(ent, out var use))
        {
            _spares.Clear();
            _items.GetCarried((ent, use), new MobItemQuery(whitelist), _spares);
            foreach (var spare in _spares)
            {
                reserve += GetSpareRounds(spare);
            }

            // Ammo boxes it carries whose rounds fit.
            if (TryGetRounds(gun, out var rounds))
            {
                _spares.Clear();
                _items.GetCarried((ent, use), new MobItemQuery(_boxes, AmmoFor: rounds), _spares);
                foreach (var box in _spares)
                {
                    reserve += GetAmmo(box);
                }
            }
        }

        comp.Reserve = reserve;
        comp.MostReserve = Math.Max(comp.MostReserve, reserve);
        if (reserve == 0)
            return MobAmmoState.Dry;

        if (reserve <= comp.MostReserve * comp.LastAmmo)
            return MobAmmoState.Last;

        return reserve <= comp.MostReserve * comp.LowAmmo ? MobAmmoState.Low : MobAmmoState.Plenty;
    }

    /// <summary>
    /// Finds ammo the mob doesn't carry for its gun, held or put away dry: a magazine or loose rounds, else an ammo
    /// box whose rounds fit. For a mob short of ammo with no fight on. A failed search waits out the restock
    /// cooldown.
    /// </summary>
    public bool TryFindRestock(EntityUid uid, out EntityUid item)
    {
        item = default;
        var now = _timing.CurTime;
        if (!TryComp<MobInventoryComponent>(uid, out var comp)
            || now < comp.NextRestock
            || !IsCalm(uid)
            || !TryComp<MobItemUseComponent>(uid, out var use))
            return false;

        if (TryGetHeldGun(uid, out var gun))
        {
            if (GetAmmoState(uid) < MobAmmoState.Low)
                return false;
        }
        else if (!TryGetStowedGun(uid, out gun))
        {
            return false;
        }

        if (!TryGetAmmoWhitelist(gun, out var whitelist, out _))
            return false;

        if (_items.TryFindLoose((uid, use), new MobItemQuery(whitelist), out item))
            return true;

        if (TryGetRounds(gun, out var rounds))
        {
            var found = _items.TryFindLoose((uid, use), new MobItemQuery(_boxes, AmmoFor: rounds), out item);
            if (found)
                return true;
        }

        comp.NextRestock = now + comp.RestockCooldown;
        return false;
    }

    /// <summary>Puts a spare the mob has picked up into a bag or pocket and readies its gun again.</summary>
    public bool StowSpare(EntityUid uid, EntityUid item)
    {
        var stowed = StowHeld(uid, item) && _items.IsCarried(uid, item);

        // Nothing took it, so it lies at the mob's feet: leave it there instead of picking it up again.
        if (!stowed)
            _items.Reject(uid, item);

        if (TryComp<MobInventoryComponent>(uid, out var comp))
            comp.NextReserveCheck = TimeSpan.Zero;

        if (TryGetHeldGun(uid, out var gun))
            Ready(uid, gun);

        return stowed;
    }

    /// <summary>Rounds a carried magazine or power cell holds, or 1 for a loose round.</summary>
    private int GetSpareRounds(EntityUid spare)
    {
        var count = new GetAmmoCountEvent();
        RaiseLocalEvent(spare, ref count);
        return count.Capacity > 0 ? count.Count : 1;
    }
}

/// <summary>How much ammo a mob has left for its held gun.</summary>
public enum MobAmmoState : byte
{
    /// <summary>Enough to fire freely, or a gun that needs no ammo.</summary>
    Plenty,

    /// <summary>At or below the low share of the most the mob has had.</summary>
    Low,

    /// <summary>At or below the last share: every round has to count.</summary>
    Last,

    /// <summary>No rounds in the gun or on the mob.</summary>
    Dry,
}
