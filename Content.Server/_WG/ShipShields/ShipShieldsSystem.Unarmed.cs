using Content.Server._WG.ShipShields;
using Content.Shared._Crescent.ShipShields;
using Content.Shared.Popups;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Server._Crescent.ShipShields;

// A generator with WGShipShieldUnarmedComponent holds its field down while any gun is bolted to its ship.
public sealed partial class ShipShieldsSystem
{
    /// <summary>Whether a generator that needs an unarmed ship stands on one with a gun bolted down.</summary>
    public bool IsWolfgateHeldByGuns(EntityUid emitter, EntityUid grid)
    {
        if (!HasComp<WGShipShieldUnarmedComponent>(emitter))
            return false;

        var guns = EntityQueryEnumerator<GunComponent, TransformComponent>();
        while (guns.MoveNext(out _, out _, out var xform))
        {
            if (xform.Anchored && xform.GridUid == grid)
                return true;
        }

        return false;
    }

    /// <summary>Drops the field of every generator whose ship has just been armed.</summary>
    private void UpdateWolfgateUnarmedShields()
    {
        var query = EntityQueryEnumerator<WGShipShieldUnarmedComponent, ShipShieldEmitterComponent>();
        while (query.MoveNext(out var uid, out _, out var emitter))
        {
            if (emitter.Shield == null || emitter.Shielded is not { } grid || !IsWolfgateHeldByGuns(uid, grid))
                continue;

            LowerWolfgateShield(grid, "guns aboard");
            var text = Loc.GetString("wg-shield-unarmed-dropped", ("generator", uid));
            _wgShieldPopup.PopupEntity(text, uid, PopupType.MediumCaution);
            PopupWolfgateShipConsoles(grid, text, PopupType.MediumCaution);
        }
    }
}