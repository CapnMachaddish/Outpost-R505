using Content.Server._Mono.Store.Components;
using Content.Server.Store.Systems;
using Content.Shared.Popups;
using Content.Shared.Store;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;

namespace Content.Server._WG.PortableUplinks;

/// <summary>Keeps portable uplinks shut away from their faction's requisition stations.</summary>
public sealed partial class WGPortableUplinkSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPortableUplinkComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<WGPortableUplinkComponent, BoundUserInterfaceMessageAttempt>(OnMessageAttempt);
        SubscribeLocalEvent<WGPortableUplinkComponent, CurrencyInsertAttemptEvent>(OnCurrencyInsert);
    }

    private void OnOpenAttempt(Entity<WGPortableUplinkComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (args.Cancelled || InReach(ent))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-portable-uplink-no-station"), ent, args.User);
    }

    /// <summary>A window left open while its holder leaves the grid buys nothing and closes.</summary>
    private void OnMessageAttempt(Entity<WGPortableUplinkComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey is not StoreUiKey.Key || InReach(ent))
            return;

        args.Cancel();
        _ui.CloseUi(ent.Owner, StoreUiKey.Key);
        _popup.PopupEntity(Loc.GetString("wg-portable-uplink-no-station"), ent, args.Actor);
    }

    private void OnCurrencyInsert(Entity<WGPortableUplinkComponent> ent, ref CurrencyInsertAttemptEvent args)
    {
        if (args.Cancelled || InReach(ent))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-portable-uplink-no-station"), ent, args.User);
    }

    /// <summary>Whether one of the uplink's company's requisition stations stands on the grid it is on.</summary>
    public bool InReach(Entity<WGPortableUplinkComponent> ent)
    {
        if (Transform(ent).GridUid is not { } grid)
            return false;

        var query = EntityQueryEnumerator<CurrencyInjectionTargetComponent, TransformComponent>();
        while (query.MoveNext(out _, out var station, out var xform))
        {
            if (station.Company == ent.Comp.Company && xform.GridUid == grid && xform.Anchored)
                return true;
        }

        return false;
    }
}
