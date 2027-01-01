using Content.Server._WG.Synthetics;
using Content.Server.Power.EntitySystems;
using Content.Server.Sericulture;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Popups;
using Content.Shared.Sericulture;

namespace Content.Server._WG.InnateOrgans;

/// <summary>Has a synthetic pay for the thread it spins from its power cell.</summary>
public sealed partial class PoweredSpinnerSystem : EntitySystem
{
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGChassisPanelSystem _chassis = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPoweredSpinnerComponent, SericultureDoAfterEvent>(OnSpun, before: new[] { typeof(SericultureSystem) });
    }

    private void OnSpun(EntityUid uid, WGPoweredSpinnerComponent comp, SericultureDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        if (_chassis.TryGetCell(uid, out var cell) && _battery.TryUseCharge(cell.Value, comp.Charge, cell.Value.Comp))
            return;

        // Handled, it makes nothing and doesn't go on.
        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-spinner-no-power"), uid, uid, PopupType.SmallCaution);
    }
}
