using Content.Server._WG.Numob;
using Content.Server.NPC.Components;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.ActionBlocker;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server.NPC.Systems;

public sealed partial class NPCCombatSystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobAimSystem _mobAim = default!;
    [Dependency] private NumobSystem _numob = default!;

    /// <summary>
    /// Where a numob shot goes: the aim point, or off by the miss distance when the miss chance rolls.
    /// </summary>
    private EntityCoordinates MobAim(EntityUid uid, EntityCoordinates target)
    {
        if (!TryComp<MobAimComponent>(uid, out var aim) || !_mobAim.RollMiss((uid, aim)))
            return target;

        return target.Offset(_random.NextVector2(aim.MissMin, aim.MissMax));
    }

    /// <summary>
    /// Whether a numob mob with no turn speed already faces its shot near enough, so the turn is left out. Each
    /// turn is sent to every client in view.
    /// </summary>
    private bool MobFacesShot(EntityUid uid, Angle goal, TransformComponent xform, NPCRangedCombatComponent combat)
    {
        return combat.RotationSpeed == null && _numob.Faces(uid, goal, xform);
    }

    /// <summary>
    /// Whether an NPC is fit to fire: not crit, stunned or asleep, and not Downed. Players keep a sidearm while
    /// Downed; NPCs don't, or a pain-downed mob keeps shooting from the floor.
    /// </summary>
    public bool CanNpcShoot(EntityUid uid)
    {
        return !HasComp<WolfmedDownedComponent>(uid) && _blocker.CanAttack(uid);
    }

    /// <summary>
    /// Holds a numob mob's next semi-automatic shot back by its <see cref="MobAimComponent.SemiAutoInterval"/>, so a
    /// pistol isn't fired at its full rate like a machine gun.
    /// </summary>
    public void PaceMobFire(EntityUid uid, GunComponent gun, NPCRangedCombatComponent combat)
    {
        if (gun.SelectedMode == SelectiveFire.SemiAuto
            && TryComp<MobAimComponent>(uid, out var aim)
            && aim.SemiAutoInterval > 0f)
            combat.ShootAccumulator = combat.ShootDelay - aim.SemiAutoInterval;
    }
}
