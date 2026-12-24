using Content.Shared._WG.RaceOni.Ring;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Audio;

namespace Content.Shared._WG.MeleeCombat;

public sealed partial class WGMeleeCombatSystem
{
    [Dependency] private WGOniRingRulesSystem _ring = default!;

    private static readonly SoundSpecifier BoutSound = new SoundCollectionSpecifier("BoxingHit");

    /// <summary>
    /// Called by the melee system for a blow that got past every defence. In a bout between these two it goes no further:
    /// it leaves no wound and costs the stamina a guard would pay. Any other blow, and any real weapon, is left alone.
    /// </summary>
    public bool TryBoutBlow(EntityUid attacker, EntityUid target, EntityUid weapon, MeleeWeaponComponent melee, bool heavy)
    {
        if (!_ring.AreOpponents(attacker, target) || weapon != attacker && !HasComp<WGOniTrainingWeaponComponent>(weapon))
            return false;

        _audio.PlayPredicted(BoutSound, target, attacker);
        // Before the bell and after it is decided, a blow costs nothing either.
        if (Comp<WGOniBoutComponent>(target).Live)
        {
            var cost = GuardCost(attacker, weapon, target, HeldWeapon(target), CurrentMode(attacker, weapon),
                BodyDamage(weapon, attacker, melee), heavy, deflect: false);
            Wind(target, cost, attacker, weapon);
        }

        return true;
    }

    /// <summary>Whether a fighter has to keep to light blows, and is told so.</summary>
    private bool KeepsToLightBlows(EntityUid user)
    {
        if (!_ring.IsHandicapped(user))
            return false;

        _popup.PopupClient(Loc.GetString("wg-oni-ring-light-only"), user, user, PopupType.Small);
        return true;
    }
}
