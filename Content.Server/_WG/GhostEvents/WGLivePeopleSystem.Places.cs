using Content.Server._NF.GameRule;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.TradeGoods.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.GhostEvents;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.GhostEvents;

// What the places of events are called, and which of them a ghost may be told of.
public sealed partial class WGLivePeopleSystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private WGLiveEventSystem _events = default!;
    [Dependency] private WGPlayerShipSystem _ships = default!;

    /// <summary>
    /// Reports an event aboard a grid. A cloaked ship gives nothing away, and what happens at a station whose own warp
    /// is for admins only is for them only too, as is an event whose line names such a station as <paramref name="other"/>.
    /// Should <paramref name="other"/> hide later, the event is held back until it is reported anew.
    /// </summary>
    public void Report(EntityUid? grid, string key, EntityUid target, LocId title, string? detail, WGLiveEventKind kind, WGLiveEventUrgency urgency,
        TimeSpan lasts, EntityUid? other = null, WGLiveEventStakes stakes = default)
    {
        if (grid is { } hull && Cloaked(hull))
        {
            _events.End(key);
            return;
        }

        // One already hidden has no name in the line, so it needn't hold the event back.
        var named = other is { } uid && !Hidden(uid) ? other : null;
        _events.Report(key, new WGLiveEvent(target, title, detail, urgency, _timing.CurTime, AdminPlace(grid) || AdminPlace(other), kind, named, stakes), lasts);
    }

    /// <summary>
    /// The first of a sorted list to report, as many as the registry shows of a kind. Those at a station whose warp is for
    /// admins are counted apart and the hidden not at all, so neither crowds out what every ghost may see.
    /// </summary>
    public IEnumerable<T> Shortlist<T>(IEnumerable<T> sorted, Func<T, EntityUid> target)
    {
        var open = 0;
        var secret = 0;
        foreach (var item in sorted)
        {
            var uid = target(item);
            if (Hidden(uid))
                continue;

            if (AdminPlace(uid) || AdminPlace(Transform(uid).GridUid) ? secret++ < _events.PerKind : open++ < _events.PerKind)
                yield return item;
        }
    }

    /// <summary>Whether a ship hides from radar altogether.</summary>
    public bool Cloaked(EntityUid grid)
    {
        return TryComp<IFFComponent>(grid, out var iff) && (iff.Flags & IFFFlags.Hide) != 0;
    }

    /// <summary>
    /// Whether a grid is a point of interest ordinary ghosts have no warp to, or a ship of an encounter that is kept off
    /// the map.
    /// </summary>
    public bool AdminPlace(EntityUid? grid)
    {
        return TryComp<WGTradeStationComponent>(grid, out var station)
               && _proto.TryIndex<PointOfInterestPrototype>(station.Id, out var poi) && poi.HideWarp
               || HiddenEncounter(grid);
    }

    /// <summary>Whether a grid belongs to an encounter that has not shown itself yet.</summary>
    public bool HiddenEncounter(EntityUid? grid)
    {
        return TryComp<WGEncounterGridComponent>(grid, out var marker)
               && TryComp<WGEncounterComponent>(marker.Encounter, out var encounter) && encounter.Hidden;
    }

    /// <summary>Whether a grid is a station, an outpost or another space point of interest.</summary>
    public bool IsStation(EntityUid grid)
    {
        return !HasComp<ShuttleDeedComponent>(grid) && (HasComp<WGTradeStationComponent>(grid) || _ships.IsStation(grid));
    }

    /// <summary>Whether a grid is somebody's: a ship, a station, or anything with a player aboard. Rocks, wrecks and open ground aren't.</summary>
    public bool IsVessel(EntityUid grid)
    {
        return HasComp<MapGridComponent>(grid) && !HasComp<MapComponent>(grid)
               && (HasComp<ShuttleDeedComponent>(grid) || HasComp<WGEncounterGridComponent>(grid) || CountAboard(grid) > 0 || IsStation(grid));
    }

    /// <summary>A grid's name, unless it is cloaked or a ship that hides its label.</summary>
    public string GridName(EntityUid grid)
    {
        var hidden = Cloaked(grid) || TryComp<IFFComponent>(grid, out var iff)
            && (iff.Flags & (IFFFlags.HideLabel | IFFFlags.HideLabelAlways)) != 0 && !IsStation(grid);
        var name = hidden ? string.Empty : Name(grid);
        return name.Length > 0 ? name : Loc.GetString("wg-live-event-unknown-ship");
    }

    /// <summary>What a <see cref="WGLivePerson.Place"/> is called.</summary>
    public string PlaceName(EntityUid place)
    {
        return TryComp<WGPoiSignalComponent>(place, out var signal) ? Loc.GetString(signal.Name) : GridName(place);
    }

    /// <summary>The site or grid something is at: see <see cref="WGLivePerson.Place"/>.</summary>
    public EntityUid? PlaceOf(TransformComponent xform)
    {
        if (xform.GridUid is { } grid && grid != xform.MapUid)
            return grid;

        if (!TryComp<WGPlanetPoiComponent>(xform.MapUid, out var pois))
            return null;

        var position = _transform.GetWorldPosition(xform);
        var x = (int) MathF.Floor(position.X);
        var y = (int) MathF.Floor(position.Y);
        foreach (var site in pois.Sites)
        {
            var bounds = site.Bounds;
            if (x >= bounds.Left && x < bounds.Right && y >= bounds.Bottom && y < bounds.Top && !TerminatingOrDeleted(site.Signal))
                return site.Signal;
        }

        return null;
    }
}
