using Content.Shared._WG.RaceOni.Kata;
using Content.Shared.Weapons.Melee;

namespace Content.Client.Weapons.Melee;

public sealed partial class MeleeWeaponSystem
{
    [Dependency] private WGKataSystem _wgKata = default!;

    private TimeSpan _wgNextGrab;

    /// <summary>Whether the heavy attack key ends a kata, and sends it if so.</summary>
    public bool WGEndsKata(EntityUid user, EntityUid weapon)
    {
        // Sent once. If the server saw it otherwise, the key does what it always does.
        if (weapon != user || Timing.CurTime < _wgNextGrab || !_wgKata.CanFinish(user, WGKataStep.Grab, null))
            return false;

        _wgNextGrab = Timing.CurTime + TimeSpan.FromSeconds(1);
        RaisePredictiveEvent(new WGKataGrabEvent());
        return true;
    }

    /// <summary>
    /// Whether the heavy attack key shoves, as it does for most with bare hands. Fists whose attack mode has a heavy blow
    /// of its own wind that up.
    /// </summary>
    public bool WGShoves(EntityUid user, EntityUid weapon, MeleeWeaponComponent melee)
    {
        return melee.AltDisarm && weapon == user && !_wgMelee.FistsWindUp(user);
    }
}
