using Content.Shared._WG.MeleeCombat;
using Content.Shared.Blocking.Components;
using Content.Shared.Damage;

namespace Content.Shared.Blocking;

public sealed partial class BlockingSystem
{
    [Dependency] private WGMeleeCombatSystem _wgMeleeCombat = default!;

    /// <summary>Whether a blocking item soaks blows without being raised: worn, or a hand shield built to block lowered.</summary>
    private bool BlocksLowered(EntityUid item, BlockingComponent blocking)
    {
        return blocking.IsClothing || HasComp<WGPassiveBlockComponent>(item);
    }

    /// <summary>
    /// Whether a hand shield is raised against this hit: its holder guards with it facing where the hit came from, and
    /// the guard pays for what the shield takes.
    /// </summary>
    private bool RaisedAgainst(EntityUid user, EntityUid shield, BlockingComponent blocking,
        DamageableComponent shieldDamage, DamageModifyEvent args)
    {
        if (BlocksLowered(shield, blocking) ||
            !_wgMeleeCombat.ShieldCovers(user, shield, _wgMeleeCombat.IncomingDirection(user, args.Tool, args.Origin)))
            return false;

        var blocked = 0f;
        foreach (var (type, amount) in args.Damage.DamageDict)
        {
            if (shieldDamage.Damage.DamageDict.ContainsKey(type))
                blocked += amount.Float();
        }

        return blocked > 0f && _wgMeleeCombat.TryShieldTake(user, shield,
            blocked * Math.Clamp(blocking.ActiveBlockFraction, 0f, 1f), args.Origin);
    }

    /// <summary>Whether a shield is held up in its holder's guard, so the damage it takes meets its raised modifier.</summary>
    private bool HeldUp(EntityUid shield, BlockingComponent blocking)
    {
        return blocking.User is { } user && TryComp<WGMeleeCombatantComponent>(user, out var combatant) &&
               combatant.Guarding && _wgMeleeCombat.HeldShield(user) == shield;
    }
}
