using Content.Server._CE.ZLevels.Core.Components;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.LandingGuide;
using Content.Shared._WG.Planets;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map.Components;

namespace Content.Server._CE.ZLevels.Core;

public sealed partial class CEZLevelsSystem
{
    [Dependency] private WGLandingSurveySystem _wgLandingSurvey = default!;

    /// <summary>How long a clear or blocked landing spot is trusted before it is looked at again.</summary>
    private static readonly TimeSpan WGLandingCheckInterval = TimeSpan.FromSeconds(0.5);

    private static readonly TimeSpan WGLandingRefusalCooldown = TimeSpan.FromSeconds(4);

    private readonly Dictionary<EntityUid, (TimeSpan Until, bool Blocked)> _wgLandingChecks = new();
    private readonly Dictionary<EntityUid, TimeSpan> _wgNextLandingRefusal = new();
    private readonly Dictionary<EntityUid, (EntityUid Plane, TimeSpan Until, bool Blocked)> _wgFloorChecks = new();

    /// <summary>
    /// True when a hull setting down gently would come to rest on something solid, such as rock or a building's walls:
    /// it holds just above instead, and its pilots are told to find clear ground. A crash still comes down regardless.
    /// </summary>
    /// <param name="fresh">Look again whatever the last look said: the hull may have slid over something since.</param>
    private bool WgHoldsOffObstacles(EntityUid grid, HashSet<EntityUid> transitSet, EntityUid ground, bool fresh = false)
    {
        if (!fresh && _wgLandingChecks.TryGetValue(grid, out var cached) && _timing.CurTime < cached.Until)
            return cached.Blocked;

        var blocked = false;
        foreach (var member in transitSet)
        {
            if (WgObstacleUnder(member, ground))
            {
                blocked = true;
                break;
            }
        }
        _wgLandingChecks[grid] = (_timing.CurTime + WGLandingCheckInterval, blocked);

        if (blocked && _timing.CurTime >= _wgNextLandingRefusal.GetValueOrDefault(grid))
        {
            _wgNextLandingRefusal[grid] = _timing.CurTime + WGLandingRefusalCooldown;
            var pilots = EntityQueryEnumerator<PilotComponent>();
            while (pilots.MoveNext(out var pilotUid, out var pilot))
            {
                if (pilot.Console is { } console && !TerminatingOrDeleted(console) && transitSet.Contains(Transform(console).GridUid ?? EntityUid.Invalid))
                    _popup.PopupEntity(Loc.GetString("wg-flight-landing-blocked"), console, pilotUid);
            }
        }
        return blocked;
    }

    /// <summary>
    /// True when a hull descending onto a planet's air layer would come down on floor there: an upper storey or roof of
    /// a building on the ground. The descend input is refused, and settling never sets it down there; with
    /// <paramref name="tell"/> its pilots are told why, as for a blocked set-down.
    /// </summary>
    public bool WgRefusesDescentOntoFloor(EntityUid grid, HashSet<EntityUid> transitSet, EntityUid plane, bool tell = true)
    {
        if (WgIsGroundLayer(plane) || !HasComp<WGPlanetLayerComponent>(plane))
            return false;

        // Asked every tick a hull is between layers, so a look is trusted as long as a set-down check is.
        bool blocked;
        if (_wgFloorChecks.TryGetValue(grid, out var cached) && cached.Plane == plane && _timing.CurTime < cached.Until)
        {
            blocked = cached.Blocked;
        }
        else
        {
            blocked = false;
            foreach (var member in transitSet)
            {
                if (TryComp<MapGridComponent>(member, out var hullGrid)
                    && _wgLandingSurvey.FloorUnder((member, hullGrid), plane))
                {
                    blocked = true;
                    break;
                }
            }

            _wgFloorChecks[grid] = (plane, _timing.CurTime + WGLandingCheckInterval, blocked);
        }

        if (blocked && tell && _timing.CurTime >= _wgNextLandingRefusal.GetValueOrDefault(grid))
        {
            _wgNextLandingRefusal[grid] = _timing.CurTime + WGLandingRefusalCooldown;
            var pilots = EntityQueryEnumerator<PilotComponent>();
            while (pilots.MoveNext(out var pilotUid, out var pilot))
            {
                if (pilot.Console is { } console && !TerminatingOrDeleted(console) && transitSet.Contains(Transform(console).GridUid ?? EntityUid.Invalid))
                    _popup.PopupEntity(Loc.GetString("wg-flight-descent-floor-blocked"), console, pilotUid);
            }
        }

        return blocked;
    }

    /// <summary>Whether a hull with lift holds its height over this plane until its pilot holds descend: a planet's ground.</summary>
    private bool WgHoldsOverGround(EntityUid grid, EntityUid plane)
    {
        return WgIsGroundLayer(plane) && WgIsPlanetFlight(grid);
    }

    /// <summary>Whether a hull is in the air right above a planet's ground: whoever steps out drops and can't climb back.</summary>
    public bool WgHoversOverGround(EntityUid grid)
    {
        return TryComp<CEZTransitMapComponent>(Transform(grid).MapUid, out var transit)
            && transit.LowerMap is { } lower
            && WgHoldsOverGround(grid, lower);
    }

    /// <summary>Whether anything hard and anchored on the ground below stands under one of the hull's real tiles.</summary>
    public bool WgObstacleUnder(EntityUid hull, EntityUid ground)
    {
        return TryComp<MapGridComponent>(hull, out var hullGrid) && TryComp<MapGridComponent>(ground, out var groundGrid)
            && _wgLandingSurvey.ObstacleUnder((hull, hullGrid), (ground, groundGrid));
    }
}
