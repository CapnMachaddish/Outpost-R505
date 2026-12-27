// SPDX-FileCopyrightText: 2024 Dvir
// SPDX-FileCopyrightText: 2024 Ed
// SPDX-FileCopyrightText: 2024 SlamBamActionman
// SPDX-FileCopyrightText: 2024 Whatstone
// SPDX-FileCopyrightText: 2025 Ilya246
//
// SPDX-License-Identifier: MPL-2.0

using Content.Shared.Damage;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Content.Server.Power.Components; // Frontier
using Content.Server.Power.EntitySystems; // Frontier
using Content.Shared.Interaction; // Frontier
using Content.Shared.Examine; // Frontier
using Content.Server.Popups; // Frontier
using Content.Shared.Power; // Frontier

namespace Content.Server.Weapons.Ranged.Systems;

public sealed partial class GunSystem
{
    [Dependency] public PopupSystem _popup = default!; // Frontier

    // WOLFGATE(Performance) START: guns mid-burst, filled from OnBurstActivated
    private readonly HashSet<EntityUid> _burstingGuns = new();
    private readonly List<EntityUid> _burstScratch = new();

    protected override void OnBurstActivated(EntityUid uid)
    {
        _burstingGuns.Add(uid);
    }
    // WOLFGATE END

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        /*
         * On server because client doesn't want to predict other's guns.
         */

        // Automatic firing without stopping if the AutoShootGunComponent component is exist and enabled
        // WOLFGATE(Performance) START: only visit bursting guns and auto-shoot guns, not every GunComponent
        _burstScratch.Clear();
        _burstScratch.AddRange(_burstingGuns);
        foreach (var uid in _burstScratch)
        {
            if (!TryComp(uid, out GunComponent? burstGun) || !burstGun.BurstActivated)
            {
                _burstingGuns.Remove(uid);
                continue;
            }

            var parent = _transform.GetParentUid(uid);
            if (burstGun.NextFire > Timing.CurTime)
            {
                // Letting go of the trigger drops the aim of a gun whose counter isn't 0, so a held one keeps it at 0.
                if (burstGun.ShotCounter != 0 && _damageableQuery.HasComp(parent))
                {
                    burstGun.ShotCounter = 0;
                    EntityManager.DirtyField(uid, burstGun, nameof(GunComponent.ShotCounter));
                }

                continue;
            }

            if (_damageableQuery.HasComp(parent))
                AttemptShoot(parent, uid, burstGun, burstGun.ShootCoordinates ?? new EntityCoordinates(uid, burstGun.DefaultDirection));
            else
                AttemptShoot(uid, uid, burstGun);
        }

        // Every ship gun has the component and nearly all of them are idle, so the gun is read only once one is on.
        var query = EntityQueryEnumerator<AutoShootGunComponent>();

        while (query.MoveNext(out var uid, out var autoShoot))
        {
            if (autoShoot.RemainingTime <= TimeSpan.Zero && !autoShoot.Enabled)
                continue;

            if (!TryComp(uid, out GunComponent? gun) || gun.BurstActivated)
                continue;

            // WOLFGATE END
            {
                // Mono
                if (autoShoot.RemainingTime <= TimeSpan.Zero)
                {
                    if (!autoShoot.Enabled)
                        continue;
                }
                else
                {
                    autoShoot.RemainingTime -= TimeSpan.FromSeconds(frameTime);
                }

                // WOLFGATE(Performance): a gun still cooling down can't fire
                if (gun.NextFire > Timing.CurTime)
                    continue;

                AttemptShoot(uid, uid, gun);
            }
        }
    }

    // New Frontiers - Shuttle Gun Power Draw - makes shuttle guns require power if they
    // have an ApcPowerReceiverComponent
    // This code is licensed under AGPLv3. See AGPLv3.txt
    private void OnGunExamine(EntityUid uid, AutoShootGunComponent component, ExaminedEvent args)
    {
        // Powered is already handled by other power components
        var enabled = Loc.GetString(component.On ? "gun-comp-enabled" : "gun-comp-disabled");

        args.PushMarkup(enabled);
    }

    private void OnActivateGun(EntityUid uid, AutoShootGunComponent component, ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        component.On ^= true;

        if (!component.On)
        {
            if (TryComp<ApcPowerReceiverComponent>(uid, out var apcPower) && component.OriginalLoad != 0)
                apcPower.Load = 1;

            DisableGun(uid, component);
            args.Handled = true;
            _popup.PopupEntity(Loc.GetString("auto-fire-disabled"), uid, args.User);
        }
        else if (CanEnable(uid, component))
        {
            if (TryComp<ApcPowerReceiverComponent>(uid, out var apcPower) && component.OriginalLoad != apcPower.Load)
                apcPower.Load = component.OriginalLoad;

            EnableGun(uid, component);
            args.Handled = true;
            _popup.PopupEntity(Loc.GetString("auto-fire-enabled"), uid, args.User);
        }
        else
        {
            _popup.PopupEntity(Loc.GetString("auto-fire-enabled-no-power"), uid, args.User);
        }
    }

    /// <summary>
    /// Tries to disable the AutoShootGun.
    /// </summary>
    public void DisableGun(EntityUid uid, AutoShootGunComponent component)
    {
        if (component.CanFire)
            component.CanFire = false;
    }

    public bool CanEnable(EntityUid uid, AutoShootGunComponent component)
    {
        var xform = Transform(uid);

        // Must be anchored to fire.
        if (!xform.Anchored)
            return false;

        // No power needed? Always works.
        if (!HasComp<ApcPowerReceiverComponent>(uid))
            return true;

        // Not switched on? Won't work.
        if (!component.On)
            return false;

        return this.IsPowered(uid, EntityManager);
    }

    public void EnableGun(EntityUid uid, AutoShootGunComponent component, TransformComponent? xform = null)
    {
        if (!component.CanFire)
            component.CanFire = true;
    }

    private void OnAnchorChange(EntityUid uid, AutoShootGunComponent component, ref AnchorStateChangedEvent args)
    {
        if (args.Anchored && CanEnable(uid, component))
            EnableGun(uid, component);
        else
            DisableGun(uid, component);
    }

    private void OnGunInit(EntityUid uid, AutoShootGunComponent component, ComponentInit args)
    {
        if (TryComp<ApcPowerReceiverComponent>(uid, out var apcPower) && component.OriginalLoad == 0)
            component.OriginalLoad = apcPower.Load;

        if (!component.On)
            return;

        if (CanEnable(uid, component))
            EnableGun(uid, component);
    }

    private void OnGunShutdown(EntityUid uid, AutoShootGunComponent component, ref ComponentShutdown args) // WOLFGATE(EngineCompat): engine v297 raises ComponentShutdown by-ref
    {
        DisableGun(uid, component);
    }

    private void OnPowerChange(EntityUid uid, AutoShootGunComponent component, ref PowerChangedEvent args)
    {
        if (args.Powered && CanEnable(uid, component))
            EnableGun(uid, component);
        else
            DisableGun(uid, component);
    }
    // End of modified code
}
