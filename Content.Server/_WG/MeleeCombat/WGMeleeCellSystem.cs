using Content.Server.PowerCell;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.Popups;

namespace Content.Server._WG.MeleeCombat;

/// <summary>
/// Pays a cell-powered body's melee swings from the cell in its power cell slot, and refuses a swing the cell can't pay.
/// </summary>
public sealed partial class WGMeleeCellSystem : EntitySystem
{
    [Dependency] private PowerCellSystem _cell = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMeleeCellPoweredComponent, WGMeleeCellChargeEvent>(OnCharge);
    }

    private void OnCharge(Entity<WGMeleeCellPoweredComponent> ent, ref WGMeleeCellChargeEvent args)
    {
        if (args.Pay)
        {
            _cell.TryUseCharge(ent, args.Charge);
            return;
        }

        if (_cell.HasCharge(ent, args.Charge))
            return;

        args.Allowed = false;
        _popup.PopupEntity(Loc.GetString("wg-melee-cell-drained"), ent, ent, PopupType.SmallCaution);
    }
}
