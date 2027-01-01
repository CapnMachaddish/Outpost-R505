using Content.Server.Administration.Logs;
using Content.Server.Power.EntitySystems;
using Content.Server._WG.Shipyard;
using Content.Shared._WG.AdBeacon;
using Content.Shared.Database;
using Content.Shared.Popups;
using Robust.Server.GameObjects;

namespace Content.Server._WG.AdBeacon;

/// <summary>The machine's window, open to anyone who reaches it, and what a sold ship keeps of it.</summary>
public sealed partial class WGAdBeaconSystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private void InitializeMachine()
    {
        Subs.BuiEvents<WGAdBeaconComponent>(WGAdBeaconUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnUiOpened);
            subs.Event<WGAdBeaconSaveMessage>(OnSave);
            subs.Event<WGAdBeaconSwitchMessage>(OnSwitch);
        });

        // The used lot copies the ship in its own handler, so the advert has to be gone by then.
        SubscribeLocalEvent<ShipSoldEvent>(OnShipSold, before: [typeof(UsedShipMarketSystem)]);
    }

    private void OnUiOpened(Entity<WGAdBeaconComponent> beacon, ref BoundUIOpenedEvent args)
    {
        UpdateWindow(beacon);
    }

    private void OnSave(Entity<WGAdBeaconComponent> beacon, ref WGAdBeaconSaveMessage args)
    {
        var settings = Clean(args.Settings);
        if (settings.Text != beacon.Comp.Text)
        {
            _adminLog.Add(LogType.Action, LogImpact.Low,
                $"{ToPrettyString(args.Actor):player} set the advert on {ToPrettyString(beacon):entity} to \"{settings.Text}\"");
        }

        beacon.Comp.Text = settings.Text;
        beacon.Comp.ShipRange = settings.ShipRange;
        beacon.Comp.ShowShip = settings.ShowShip;
        beacon.Comp.Saves++;

        if (settings.Text.Length == 0)
            TrySetEnabled(beacon, false);

        UpdateWindow(beacon);
    }

    private void OnSwitch(Entity<WGAdBeaconComponent> beacon, ref WGAdBeaconSwitchMessage args)
    {
        if (args.Enabled && string.IsNullOrWhiteSpace(beacon.Comp.Text))
            Refuse(beacon, args.Actor, "wg-ad-beacon-popup-no-text");
        else if (args.Enabled && !HasCash(beacon))
            Refuse(beacon, args.Actor, "wg-ad-beacon-popup-no-cash");
        else if (!TrySetEnabled(beacon, args.Enabled))
            Refuse(beacon, args.Actor, "wg-ad-beacon-popup-loose");

        UpdateWindow(beacon);
    }

    private void OnShipSold(ref ShipSoldEvent args)
    {
        var query = AllEntityQuery<WGAdBeaconComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var beacon, out var xform))
        {
            if (xform.GridUid != args.Shuttle)
                continue;

            beacon.Text = string.Empty;
            TrySetEnabled((uid, beacon), false);
        }
    }

    private void Refuse(EntityUid beacon, EntityUid user, LocId reason)
    {
        _popup.PopupEntity(Loc.GetString(reason), beacon, user);
    }

    private WGAdBeaconSettings Clean(WGAdBeaconSettings settings)
    {
        return settings with
        {
            Text = CleanText(settings.Text),
            ShipRange = ClampShipRange(settings.ShipRange),
        };
    }

    private string CleanText(string? text)
    {
        // Adverts are shown on one line.
        var clean = (text ?? string.Empty).ReplaceLineEndings(" ").Trim();
        var limit = _cfg.GetCVar(WGAdBeaconCVars.MaxTextLength);
        if (clean.Length <= limit)
            return clean;

        if (limit > 0 && char.IsHighSurrogate(clean[limit - 1]))
            limit--;

        return clean[..limit].TrimEnd();
    }

    private int ClampShipRange(float range)
    {
        var min = _cfg.GetCVar(WGAdBeaconCVars.ShipRange);
        return (int) Math.Clamp(range, min, Math.Max(min, _cfg.GetCVar(WGAdBeaconCVars.ShipRangeMax)));
    }

    private WGAdBeaconStatus GetStatus(Entity<WGAdBeaconComponent> beacon)
    {
        if (!beacon.Comp.Enabled)
            return WGAdBeaconStatus.Off;

        if (!this.IsPowered(beacon, EntityManager))
            return WGAdBeaconStatus.NoPower;

        if (!CanAfford(beacon))
            return WGAdBeaconStatus.OutOfFunds;

        return WGAdBeaconStatus.On;
    }

    private void UpdateWindow(Entity<WGAdBeaconComponent> beacon)
    {
        var settings = Clean(new WGAdBeaconSettings(
            beacon.Comp.Text,
            (int) beacon.Comp.ShipRange,
            beacon.Comp.ShowShip));

        var state = new WGAdBeaconState(settings, beacon.Comp.Enabled, GetStatus(beacon), beacon.Comp.Saves);
        _ui.SetUiState(beacon.Owner, WGAdBeaconUiKey.Key, state);
    }

    private void UpdateOpenWindows()
    {
        var query = EntityQueryEnumerator<WGAdBeaconComponent>();
        while (query.MoveNext(out var uid, out var beacon))
        {
            if (_ui.IsUiOpen(uid, WGAdBeaconUiKey.Key))
                UpdateWindow((uid, beacon));
        }
    }
}
