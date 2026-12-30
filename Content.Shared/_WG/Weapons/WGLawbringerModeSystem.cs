using Content.Shared._Goobstation.Weapons.AmmoSelector;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Weapons;

/// <summary>Applies the selected Lawbringer program on both the server and the predicting client.</summary>
public sealed partial class WGLawbringerModeSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    private static readonly ProtoId<SelectableAmmoPrototype> Rapid = "WGLawbringerRapidFire";
    private static readonly ProtoId<SelectableAmmoPrototype> Scatter = "WGLawbringerScatterShot";
    private static readonly ProtoId<SelectableAmmoPrototype> DoubleWhammy = "WGLawbringerDoubleWhammy";

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AmmoSelectorComponent, GunRefreshModifiersEvent>(OnRefresh);
    }

    /// <summary>Apply temporary modifiers for the selected mode.</summary>
    private void OnRefresh(Entity<AmmoSelectorComponent> ent, ref GunRefreshModifiersEvent args)
    {
        if (args.Gun.Owner != ent.Owner || ent.Comp.CurrentlySelected is not { } mode)
            return;

        var rapid = mode == Rapid;
        var gun = args.Gun.Comp;
        if (ent.Comp.Prototypes.Contains(Rapid))
        {
            var trigger = rapid ? SelectiveFire.FullAuto : SelectiveFire.SemiAuto;
            if (gun.SelectedMode != trigger || gun.AvailableModes != trigger)
            {
                gun.SelectedMode = trigger;
                gun.AvailableModes = trigger;
                gun.CurrentAngle = Angle.Zero;
                Dirty(ent.Owner, gun);
            }
        }

        if (!rapid && mode != Scatter && mode != DoubleWhammy)
            return;

        // The selector's ChangeWeaponFireRate flag would overwrite the base rate permanently.
        args.FireRate = _prototypes.Index(mode).FireRate;
    }

    /// <summary>the rabbit is right sometimes - apply rapid fire before vest.</summary>
    internal static void ApplyBaseSpread(AmmoSelectorComponent selector, ref GunRefreshModifiersEvent args)
    {
        if (selector.CurrentlySelected != Rapid)
            return;

        args.MinAngle = Angle.FromDegrees(2);
        args.MaxAngle = Angle.FromDegrees(16);
        args.AngleIncrease = Angle.FromDegrees(3);
        args.AngleDecay = Angle.FromDegrees(16);
    }
}
