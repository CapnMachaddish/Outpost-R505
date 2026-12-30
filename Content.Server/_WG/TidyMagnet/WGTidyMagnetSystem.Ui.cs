using Content.Server.Popups;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.TidyMagnet;
using Content.Shared.Access.Systems;
using Content.Shared.Administration;
using Content.Shared.Administration.Managers;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Tools.Systems;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.TidyMagnet;

/// <summary>A tidy magnet's window, and linking its target with a multitool.</summary>
public sealed partial class WGTidyMagnetSystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private ISharedAdminManager _admin = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private WGShipAccessSystem _shipAccess = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private const string LinkQuality = "Pulsing";

    /// <summary>How long a multitool remembers the magnet it was used on.</summary>
    private static readonly TimeSpan LinkTime = TimeSpan.FromMinutes(1);

    private void InitializeUi()
    {
        SubscribeLocalEvent<WGTidyMagnetComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGTidyMagnetComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WGTidyMagnetLinkComponent, BeforeRangedInteractEvent>(OnLinkUsed);
        SubscribeLocalEvent<WGTidyMagnetComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<WGTidyMagnetComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<WGTidyMagnetComponent, BoundUserInterfaceMessageAttempt>(OnMessageAttempt);
        Subs.BuiEvents<WGTidyMagnetComponent>(WGTidyMagnetUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnUiOpened);
            subs.Event<WGTidyMagnetSettingsMessage>(OnSettings);
            subs.Event<WGTidyMagnetPassMessage>(OnPass);
            subs.Event<WGTidyMagnetClearTargetMessage>(OnClearTarget);
            subs.Event<WGTidyMagnetPickMessage>(OnPick);
            subs.Event<BoundUIClosedEvent>(OnUiClosed);
        });
    }

    private void OnExamined(Entity<WGTidyMagnetComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        // Whoever looks at a station's magnet can't link it, so they aren't told how.
        args.PushMarkup(Loc.GetString(ent.Comp.StaffOnly && ent.Comp.Status == WGTidyMagnetStatus.TargetGone
            ? "wg-tidy-magnet-status-targetgone-station"
            : WGTidyMagnetText.Status(ent.Comp.Status)));
    }

    /// <summary>Whether somebody is staff at work: an active admin who may spawn or map.</summary>
    private bool IsStaff(EntityUid user)
    {
        return _admin.HasAdminFlag(user, AdminFlags.Spawn) || _admin.HasAdminFlag(user, AdminFlags.Mapping);
    }

    /// <summary>
    /// Whether somebody may change this magnet: staff alone for a station's, else by its access list and the ship's.
    /// </summary>
    private bool MayConfigure(EntityUid magnet, EntityUid user)
    {
        if (CompOrNull<WGTidyMagnetComponent>(magnet)?.StaffOnly == true)
        {
            if (IsStaff(user))
                return true;

            RefuseVisitor(magnet, user);
            return false;
        }

        if (_access.IsAllowed(user, magnet) && (!HasComp<WGHullTidyMagnetComponent>(magnet) || IsShipCrew(magnet, user)))
            return true;

        _popup.PopupEntity(Loc.GetString("wg-tidy-magnet-denied"), magnet, user, PopupType.SmallCaution);
        return false;
    }

    private void RefuseVisitor(EntityUid magnet, EntityUid user)
    {
        _popup.PopupEntity(Loc.GetString("wg-tidy-magnet-staff-only"), magnet, user);
    }

    /// <summary>Tells a visitor why no window opens. ActivatableUI itself says nothing.</summary>
    private void OnActivate(Entity<WGTidyMagnetComponent> ent, ref ActivateInWorldEvent args)
    {
        if (ent.Comp.StaffOnly && !IsStaff(args.User))
            RefuseVisitor(ent, args.User);
    }

    private void OnOpenAttempt(Entity<WGTidyMagnetComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (ent.Comp.StaffOnly && !IsStaff(args.User))
            args.Cancel();
    }

    /// <summary>Drops whatever a client that isn't staff sends to the window, a request to open it included.</summary>
    private void OnMessageAttempt(Entity<WGTidyMagnetComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (ent.Comp.StaffOnly && !IsStaff(args.Actor))
            args.Cancel();
    }

    /// <summary>
    /// Whether somebody belongs aboard the magnet's ship: its owner, or a card on its allow list or in its linked crew
    /// or company. A ship nobody bought takes anyone.
    /// </summary>
    private bool IsShipCrew(EntityUid magnet, EntityUid user)
    {
        if (Transform(magnet).GridUid is not { } grid || !TryComp<WGShipAccessComponent>(grid, out var access) ||
            _shipAccess.CanManage(user, grid))
            return true;

        if (!_shipAccess.TryGetWornCard(user, out var card) || !_shipAccess.TryGetKey(card, out var key))
            return false;

        return _shipAccess.TryGetEntry(access, key, out _) ||
               access.Mode == WGShipAccessMode.Crew && access.CrewKeys.Contains(key) ||
               access.Mode == WGShipAccessMode.Company && access.CompanyKeys.Contains(key);
    }

    private void OnUiOpened(Entity<WGTidyMagnetComponent> ent, ref BoundUIOpenedEvent args)
    {
        // However it came to be opened.
        if (ent.Comp.StaffOnly && !IsStaff(args.Actor))
        {
            _ui.CloseUi(ent.Owner, WGTidyMagnetUiKey.Key, args.Actor);
            return;
        }

        UpdateUi(ent);
    }

    private void OnSettings(Entity<WGTidyMagnetComponent> ent, ref WGTidyMagnetSettingsMessage args)
    {
        if (MayConfigure(ent, args.Actor) && args.Settings.Clamped(ent.Comp.MaxReach) is { } settings)
        {
            ent.Comp.Settings = settings;
            LogChange(ent, args.Actor, $"settings are now {settings.Describe()}");
            // What was readied under the old settings is looked at again.
            ent.Comp.Ready.Clear();
            ForgetVerdicts(ent.Comp);
            foreach (var pile in _piles.Values)
            {
                ForgetVerdicts(pile);
            }

            ent.Comp.NextScan = _timing.CurTime;
        }

        UpdateUi(ent);
    }

    private void OnPass(Entity<WGTidyMagnetComponent> ent, ref WGTidyMagnetPassMessage args)
    {
        if (TryComp<WGHullTidyMagnetComponent>(ent, out var hull) && MayConfigure(ent, args.Actor))
        {
            hull.PassEnd = args.Start ? _timing.CurTime + hull.PassLimit : null;
            LogChange(ent, args.Actor, args.Start ? "started a pass" : "stopped the pass");
            ent.Comp.NextScan = _timing.CurTime;
        }

        UpdateUi(ent);
    }

    private void OnClearTarget(Entity<WGTidyMagnetComponent> ent, ref WGTidyMagnetClearTargetMessage args)
    {
        if (MayConfigure(ent, args.Actor))
        {
            if (args.Overflow)
                SetOverflow(ent, null);
            else
                SetTarget(ent, null, null);

            LogChange(ent, args.Actor, args.Overflow ? "went back to the nearest disposal unit" : "went back to the tile in front");
        }

        UpdateUi(ent);
    }

    /// <summary>Links the disposal unit a full pile overflows into, or with null goes back to the nearest one.</summary>
    public void SetOverflow(Entity<WGTidyMagnetComponent> ent, EntityUid? unit)
    {
        ent.Comp.OverflowUnit = unit;
        ent.Comp.NextUnitSearch = TimeSpan.Zero;
        UpdateUi(ent);
    }

    /// <summary>Points a magnet at an entity, at a tile of its grid, or with neither at the floor in front of it.</summary>
    public void SetTarget(Entity<WGTidyMagnetComponent> ent, EntityUid? target, Vector2i? tile)
    {
        ent.Comp.Target = target;
        ent.Comp.TargetTile = target == null ? tile : null;
        ent.Comp.TargetLost = false;
        ent.Comp.NearestUnit = null;
        ent.Comp.NextUnitSearch = TimeSpan.Zero;
        ReleaseAll(ent.Comp);
        ent.Comp.Ready.Clear();
        ent.Comp.NextScan = _timing.CurTime;
        UpdateUi(ent);
    }

    private void UpdateUi(Entity<WGTidyMagnetComponent> ent)
    {
        if (!_ui.IsUiOpen(ent.Owner, WGTidyMagnetUiKey.Key))
            return;

        TidyTarget target = default;
        var xform = Transform(ent);
        var found = TryComp<MapGridComponent>(xform.GridUid, out var grid) &&
                    FindTarget((ent.Owner, ent.Comp, xform), (xform.GridUid.Value, grid), out target);
        var hull = CompOrNull<WGHullTidyMagnetComponent>(ent);
        var unit = found && target.Kind is TidyTargetKind.Floor or TidyTargetKind.Surface
            ? FindUnit((ent.Owner, ent.Comp, xform), (xform.GridUid!.Value, grid!), target, _timing.CurTime)
            : null;
        _ui.SetUiState(ent.Owner, WGTidyMagnetUiKey.Key, new WGTidyMagnetState(
            ent.Comp.Settings.Clone(),
            ent.Comp.Status,
            target.Uid is { } uid ? Name(uid) : null,
            found ? target.Coordinates.Position : null,
            ent.Comp.MaxReach,
            hull != null,
            hull?.PassEnd != null,
            unit is { } name ? Name(name) : null,
            ent.Comp.OverflowUnit != null,
            ServerSet,
            unit is { } place ? Transform(place).LocalPosition : null,
            ent.Comp.TargetRange,
            ent.Comp.StaffOnly,
            ent.Comp.PlacedThisRound,
            GetNetEntity(ent.Comp.PickFor)));
    }

    /// <summary>
    /// A multitool used on a magnet remembers it, and the next click links the target. Used on it again, the next click
    /// links the disposal unit for the overflow; a third time, it forgets the magnet.
    /// </summary>
    private void OnInteractUsing(Entity<WGTidyMagnetComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tool.HasQuality(args.Used, LinkQuality))
            return;

        args.Handled = true;
        if (!MayConfigure(ent, args.User))
            return;

        var link = EnsureComp<WGTidyMagnetLinkComponent>(args.Used);
        link.Magnet = ent;
        link.Expires = _timing.CurTime + LinkTime;
        link.Overflow = false;
        _popup.PopupEntity(Loc.GetString("wg-tidy-magnet-link-start"), ent, args.User);
    }

    /// <summary>What a remembering multitool is used on becomes the magnet's target: a thing to fill, or the floor there.</summary>
    private void OnLinkUsed(Entity<WGTidyMagnetLinkComponent> ent, ref BeforeRangedInteractEvent args)
    {
        if (args.Handled)
            return;

        if (_timing.CurTime > ent.Comp.Expires || !TryComp<WGTidyMagnetComponent>(ent.Comp.Magnet, out var magnet))
        {
            RemComp(ent, ent.Comp);
            return;
        }

        if (!args.CanReach)
            return;

        args.Handled = true;
        var machine = ent.Comp.Magnet;
        if (magnet.StaffOnly && !MayConfigure(machine, args.User))
        {
            RemComp(ent, ent.Comp);
            return;
        }

        if (args.Target == machine)
        {
            if (!ent.Comp.Overflow)
            {
                ent.Comp.Overflow = true;
                ent.Comp.Expires = _timing.CurTime + LinkTime;
                _popup.PopupEntity(Loc.GetString("wg-tidy-magnet-link-overflow"), machine, args.User);
                return;
            }

            RemComp(ent, ent.Comp);
            _popup.PopupEntity(Loc.GetString("wg-tidy-magnet-link-cancelled"), machine, args.User);
            return;
        }

        if (!MayConfigure(machine, args.User))
            return;

        // A thing that can't be filled stands on a floor tile that can.
        var clicked = args.Target is { } target && KindOfTarget(target) != null ? args.Target : null;
        if (TryLink((machine, magnet), args.User, clicked, args.ClickLocation, ent.Comp.Overflow, out var message))
            RemComp(ent, ent.Comp);

        _popup.PopupEntity(message, args.User, args.User);
    }

    /// <summary>
    /// Points a magnet's target or its overflow at a thing, or the target at the floor there. The caller has checked who
    /// asks; everything about the place is checked here. Gives the line that says what came of it.
    /// </summary>
    private bool TryLink(Entity<WGTidyMagnetComponent> ent, EntityUid user, EntityUid? target, EntityCoordinates place, bool overflow,
        out string message)
    {
        var xform = Transform(ent);
        if (!place.IsValid(EntityManager) || xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid) ||
            _transform.GetGrid(place) != gridUid || target is { } thing && Transform(thing).ParentUid != gridUid)
        {
            message = Loc.GetString("wg-tidy-magnet-link-other-grid");
            return false;
        }

        if (overflow && (target == null || KindOfTarget(target.Value) != TidyTargetKind.Disposal))
        {
            message = Loc.GetString("wg-tidy-magnet-link-no-unit");
            return false;
        }

        var spot = _transform.WithEntityId(place, gridUid);
        var tile = _map.LocalToTile(gridUid, grid, spot);
        if (((target is { } there ? Transform(there).LocalPosition : spot.Position) - xform.LocalPosition).Length() > ent.Comp.TargetRange)
        {
            message = Loc.GetString("wg-tidy-magnet-link-far", ("range", (int) ent.Comp.TargetRange));
            return false;
        }

        if (target == null && (!_map.TryGetTileRef(gridUid, grid, tile, out var floor) || floor.Tile.IsEmpty ||
                               _turf.IsTileBlocked(floor, CollisionGroup.Impassable)))
        {
            message = Loc.GetString("wg-tidy-magnet-link-no-floor");
            return false;
        }

        if (overflow)
            SetOverflow(ent, target);
        else
            SetTarget(ent, target, tile);

        var name = target is { } linked ? Name(linked) : null;
        LogChange(ent, user, overflow ? $"set its disposal unit to {name}" : $"set its drop-off to {name ?? "the floor"} at {tile}");
        message = overflow
            ? Loc.GetString("wg-tidy-magnet-linked-overflow", ("target", name!))
            : name != null
                ? Loc.GetString("wg-tidy-magnet-linked", ("target", name))
                : Loc.GetString("wg-tidy-magnet-linked-floor");
        return true;
    }

    /// <summary>Takes what staff clicked in the world. The client only offers what fits, and none of that is trusted.</summary>
    private void OnPick(Entity<WGTidyMagnetComponent> ent, ref WGTidyMagnetPickMessage args)
    {
        ent.Comp.PickFor = null;
        if (!ent.Comp.StaffOnly || !MayConfigure(ent, args.Actor))
            return;

        EntityUid? target = null;
        if (args.Target is { } net)
        {
            // Something that can't be filled is refused here, not taken for the floor under it.
            if (!TryGetEntity(net, out target) || KindOfTarget(target.Value) is not { } kind ||
                !args.Overflow && kind == TidyTargetKind.Disposal)
            {
                _popup.PopupCursor(Loc.GetString(args.Overflow ? "wg-tidy-magnet-link-no-unit" : "wg-tidy-magnet-link-no-fit"), args.Actor);
                UpdateUi(ent);
                return;
            }
        }

        TryLink(ent, args.Actor, target, GetCoordinates(args.Spot), args.Overflow, out var message);
        _popup.PopupCursor(message, args.Actor);
        UpdateUi(ent);
    }

    private void OnUiClosed(Entity<WGTidyMagnetComponent> ent, ref BoundUIClosedEvent args)
    {
        if (ent.Comp.PickFor == args.Actor)
            ent.Comp.PickFor = null;
    }

    /// <summary>Notes in the admin log who changed a magnet, how and where.</summary>
    private void LogChange(EntityUid magnet, EntityUid user, string what)
    {
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(user):player} changed {ToPrettyString(magnet):magnet} at {Transform(magnet).Coordinates}: {what}");
    }
}
