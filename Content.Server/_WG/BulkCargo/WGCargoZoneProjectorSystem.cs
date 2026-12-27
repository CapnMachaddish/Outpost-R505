using System.Linq;
using Content.Server._WG.Companies;
using Content.Server._WG.RoundSetup;
using Content.Shared._WG.TradeGoods;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Maps;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._WG.BulkCargo;

/// <summary>
/// The deployable marker projector: clicking a tile places a corner at range, a second click pairs the markers into a
/// zone and spends the projector, and dropping the projector destroys it and its waiting corner. A marker can be removed
/// with an empty hand, which drops its zone.
/// </summary>
public sealed partial class WGCargoZoneProjectorSystem : EntitySystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGCargoDeliveryZoneSystem _zones = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGRoundSetupSystem _crews = default!;
    [Dependency] private WGCompanySystem _companies = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGCargoZoneProjectorComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<WGCargoZoneProjectorComponent, DroppedEvent>(OnDropped);
        SubscribeLocalEvent<WGCargoZoneProjectorComponent, ComponentShutdown>(OnProjectorShutdown);
        SubscribeLocalEvent<WGCargoZoneCornerComponent, InteractHandEvent>(OnCornerRemoved);
    }

    private void OnAfterInteract(Entity<WGCargoZoneProjectorComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.ClickLocation.IsValid(EntityManager))
            return;

        args.Handled = true;
        var user = args.User;

        if (!_interaction.InRangeUnobstructed(user, args.ClickLocation, ent.Comp.Range))
        {
            _popup.PopupEntity(Loc.GetString("wg-bulk-zone-too-far"), ent.Owner, user);
            return;
        }

        if (!_turf.TryGetTileRef(args.ClickLocation, out var tileRef) || _turf.IsSpace(tileRef.Value))
        {
            _popup.PopupEntity(Loc.GetString("wg-bulk-zone-space"), ent.Owner, user);
            return;
        }

        var grid = tileRef.Value.GridUid;
        var centre = _turf.GetTileCenter(tileRef.Value);
        if (!MayPlace(grid, centre, ent.Comp.VendorRange))
        {
            _popup.PopupEntity(Loc.GetString("wg-bulk-zone-vendor-far", ("range", (int) ent.Comp.VendorRange)), ent.Owner, user);
            return;
        }

        if (ent.Comp.Pending is not { } pending || TerminatingOrDeleted(pending))
        {
            var marker = SpawnAttachedTo(ent.Comp.Marker, centre);
            Stamp(marker, user);
            ent.Comp.Pending = marker;
            ent.Comp.PendingGrid = grid;
            _popup.PopupEntity(Loc.GetString("wg-bulk-zone-corner-set"), ent.Owner, user);
            return;
        }

        if (ent.Comp.PendingGrid != grid)
        {
            _popup.PopupEntity(Loc.GetString("wg-bulk-zone-other-grid"), ent.Owner, user);
            return;
        }

        // Both corners must still qualify when the zone opens; a first corner that no longer does is taken down and the
        // projector waits for a new first corner.
        if (!MayPlace(grid, Transform(pending).Coordinates, ent.Comp.VendorRange))
        {
            DeletePending(ent);
            _popup.PopupEntity(Loc.GetString("wg-bulk-zone-pending-far", ("range", (int) ent.Comp.VendorRange)), ent.Owner, user);
            return;
        }

        var second = SpawnAttachedTo(ent.Comp.Marker, centre);
        Stamp(second, user);
        if (!_zones.TryPair(pending, second, out var id, out var error) || !_zones.TryZone(id, out var zone))
        {
            QueueDel(second);
            _popup.PopupEntity(Loc.GetString(error ?? "wg-bulk-zone-failed"), ent.Owner, user);
            return;
        }

        var count = _zones.Count(zone);
        _popup.PopupEntity(Loc.GetString("wg-bulk-zone-formed",
            ("free", count.Free), ("blocked", count.Blocked + count.Space)), ent.Owner, user);

        // One projector, one zone.
        ent.Comp.Pending = null;
        ent.Comp.PendingGrid = null;
        QueueDel(ent.Owner);
    }

    private void OnDropped(Entity<WGCargoZoneProjectorComponent> ent, ref DroppedEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        DeletePending(ent);
        _popup.PopupEntity(Loc.GetString("wg-bulk-zone-projector-dropped"), ent.Owner, args.User);
        QueueDel(ent.Owner);
    }

    private void OnProjectorShutdown(Entity<WGCargoZoneProjectorComponent> ent, ref ComponentShutdown args)
    {
        DeletePending(ent);
    }

    private void OnCornerRemoved(Entity<WGCargoZoneCornerComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!MayRemove(ent.Owner, args.User))
        {
            _popup.PopupEntity(Loc.GetString("wg-bulk-zone-not-yours"), ent.Owner, args.User);
            return;
        }

        _zones.Unpair(ent.Owner);
        _popup.PopupEntity(Loc.GetString("wg-bulk-zone-removed"), ent.Owner, args.User);
        QueueDel(ent.Owner);
    }

    /// <summary>Whether a grid sells through trade vendors: a station, where zones are kept near the vendors and their placers.</summary>
    public bool VendorGrid(EntityUid grid)
    {
        var vendors = EntityQueryEnumerator<WGTradeVendorComponent, TransformComponent>();
        while (vendors.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == grid)
                return true;
        }

        return false;
    }

    /// <summary>Whether a corner may stand here: anywhere on a ship, within range of a trade vendor on a station.</summary>
    public bool MayPlace(EntityUid grid, EntityCoordinates at, float range)
    {
        var point = _transform.ToMapCoordinates(at);
        var onStation = false;
        var vendors = EntityQueryEnumerator<WGTradeVendorComponent, TransformComponent>();
        while (vendors.MoveNext(out var vendor, out _, out var xform))
        {
            if (xform.GridUid != grid)
                continue;

            onStation = true;
            var position = _transform.GetMapCoordinates(vendor, xform);
            if (position.MapId == point.MapId && (position.Position - point.Position).Length() <= range)
                return true;
        }

        return !onStation;
    }

    /// <summary>
    /// Whether a user may take a corner down: anyone on a ship; on a vendor's station, the placer, their crew or their
    /// company. A corner with no placer on record is anyone's.
    /// </summary>
    public bool MayRemove(EntityUid corner, EntityUid user)
    {
        if (!TryComp<WGCargoZoneCornerComponent>(corner, out var comp) || comp.Placer is not { } placer
            || Transform(corner).GridUid is not { } grid || !VendorGrid(grid))
            return true;

        if (!TryComp<ActorComponent>(user, out var actor))
            return false;

        var session = actor.PlayerSession;
        if (session.UserId == placer || _crews.CrewMembers(placer).Contains(session.UserId))
            return true;

        // The player-run company, not the job faction everyone on one side shares.
        return comp.PlacerCompany is { } company && _companies.ActiveCompanyIdOf(session) == company;
    }

    /// <summary>Records who placed a corner, and their player-run company.</summary>
    private void Stamp(EntityUid corner, EntityUid user)
    {
        if (!TryComp<WGCargoZoneCornerComponent>(corner, out var comp) || !TryComp<ActorComponent>(user, out var actor))
            return;

        comp.Placer = actor.PlayerSession.UserId;
        comp.PlacerCompany = _companies.ActiveCompanyIdOf(actor.PlayerSession);
    }

    /// <summary>Destroys the first corner a projector placed, if it still stands.</summary>
    private void DeletePending(Entity<WGCargoZoneProjectorComponent> ent)
    {
        if (ent.Comp.Pending is { } pending && !TerminatingOrDeleted(pending))
            QueueDel(pending);

        ent.Comp.Pending = null;
        ent.Comp.PendingGrid = null;
    }
}
