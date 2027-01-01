using Content.Shared._Goobstation.Weapons.AmmoSelector;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Weapons;

/// <summary>Installs a mode on the targeted Lawbringer without changing its current selection.</summary>
public sealed partial class WGLawbringerUpgradeSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly EntProtoId Lawbringer = "WeaponEnergyGunLawbringer";

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLawbringerUpgradeComponent, AfterInteractEvent>(OnInstall);
    }

    private void OnInstall(Entity<WGLawbringerUpgradeComponent> chip, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target ||
            TerminatingOrDeleted(chip.Owner) || EntityManager.IsQueuedForDeletion(chip.Owner) ||
            MetaData(target).EntityPrototype?.ID != Lawbringer.Id ||
            !TryComp<AmmoSelectorComponent>(target, out var selector))
            return;

        args.Handled = true;
        if (selector.Prototypes.Contains(chip.Comp.Mode))
        {
            _popup.PopupEntity(Loc.GetString("wg-lawbringer-already-installed"), target, args.User);
            return;
        }

        selector.Prototypes = new(selector.Prototypes) { chip.Comp.Mode };
        Dirty(target, selector);
        _popup.PopupEntity(Loc.GetString("wg-lawbringer-installed", ("chip", chip.Owner)), target, args.User);
        QueueDel(chip.Owner);
    }
}
