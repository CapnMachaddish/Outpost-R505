using Content.Server.Power.Components;
using Content.Shared._WG.Lattice;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Lattice;

/// <summary>
/// Fittings that make the Coda easier on a ship, each only while powered and anchored: a surge bus holds its power, a
/// watch lamp keeps boarders off the floor round it, a hull scrubber bleeds off soaked-in Drift and a survey array
/// clears its scopes.
/// </summary>
public sealed partial class WGCodaGearSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGLatticeSystem _lattice = default!;

    private const float Interval = 2f;

    private float _accumulator;
    private readonly HashSet<EntityUid> _surge = new();
    private readonly Dictionary<EntityUid, float> _scrub = new();
    private readonly Dictionary<EntityUid, float> _scopes = new();
    private readonly Dictionary<EntityUid, List<(EntityUid Lamp, float Range)>> _lamps = new();
    private readonly List<EntityUid> _lapsed = new();

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _accumulator += frameTime;
        if (_accumulator < Interval)
            return;

        _accumulator -= Interval;
        Refresh();
        Scrub(Interval);
    }

    /// <summary>Whether a surge bus is holding a ship's power steady.</summary>
    public bool HoldsPower(EntityUid grid)
    {
        return _surge.Contains(grid);
    }

    /// <summary>Points of soaked-in Drift a ship's scrubbers clear a minute.</summary>
    public float ScrubRate(EntityUid grid)
    {
        return _scrub.GetValueOrDefault(grid);
    }

    /// <summary>Whether a spot aboard is in a watch lamp's light.</summary>
    public bool Watched(EntityUid grid, EntityCoordinates at)
    {
        if (!_lamps.TryGetValue(grid, out var lamps))
            return false;

        foreach (var (lamp, range) in lamps)
        {
            if (!TerminatingOrDeleted(lamp) && _transform.InRange(Transform(lamp).Coordinates, at, range))
                return true;
        }

        return false;
    }

    /// <summary>Sounds every watch lamp aboard. Returns whether any did.</summary>
    public bool Alarm(EntityUid grid)
    {
        if (!_lamps.TryGetValue(grid, out var lamps))
            return false;

        var any = false;
        foreach (var (lamp, _) in lamps)
        {
            if (!TryComp<WGCodaWatchLampComponent>(lamp, out var comp))
                continue;

            _audio.PlayPvs(comp.Alarm, lamp);
            any = true;
        }

        return any;
    }

    /// <summary>
    /// Bleeds soaked-in Drift off every ship with a running scrubber that is out of the Coda, crewed or not. The hull's
    /// Drift follows it down the next time someone is aboard.
    /// </summary>
    public void Scrub(float seconds)
    {
        foreach (var (grid, rate) in _scrub)
        {
            if (!TryComp<WGDriftComponent>(grid, out var drift) || drift.Residue <= 0f)
                continue;

            var point = _transform.GetMapCoordinates(grid);
            if (_lattice.BandOf(point, out var profile) != null && profile != null && Transform(grid).MapUid is { } map
                && _lattice.Locate(map, point.Position).Band >= profile.HazardBand)
                continue;

            drift.Residue = Math.Max(0f, drift.Residue - rate * seconds / 60f);
        }
    }

    /// <summary>Works out again which ships have which fittings running.</summary>
    public void Refresh()
    {
        _surge.Clear();
        _scrub.Clear();
        _scopes.Clear();
        _lamps.Clear();

        var buses = EntityQueryEnumerator<WGCodaSurgeBusComponent, ApcPowerReceiverComponent, TransformComponent>();
        while (buses.MoveNext(out _, out _, out var power, out var xform))
        {
            if (Running(power, xform, out var grid))
                _surge.Add(grid);
        }

        var scrubbers = EntityQueryEnumerator<WGHullScrubberComponent, ApcPowerReceiverComponent, TransformComponent>();
        while (scrubbers.MoveNext(out _, out var scrubber, out var power, out var xform))
        {
            if (Running(power, xform, out var grid))
                _scrub[grid] = MathF.Max(_scrub.GetValueOrDefault(grid), scrubber.Rate);
        }

        var lamps = EntityQueryEnumerator<WGCodaWatchLampComponent, ApcPowerReceiverComponent, TransformComponent>();
        while (lamps.MoveNext(out var uid, out var lamp, out var power, out var xform))
        {
            if (!Running(power, xform, out var grid))
                continue;

            if (!_lamps.TryGetValue(grid, out var list))
            {
                list = new List<(EntityUid, float)>();
                _lamps[grid] = list;
            }

            list.Add((uid, lamp.Range));
        }

        var arrays = EntityQueryEnumerator<WGSurveyArrayComponent, ApcPowerReceiverComponent, TransformComponent>();
        while (arrays.MoveNext(out _, out var array, out var power, out var xform))
        {
            if (Running(power, xform, out var grid))
                _scopes[grid] = MathF.Max(_scopes.GetValueOrDefault(grid), array.Range);
        }

        _lapsed.Clear();
        var scoped = EntityQueryEnumerator<WGSurveyScopeComponent, MapGridComponent>();
        while (scoped.MoveNext(out var uid, out _, out _))
        {
            if (!_scopes.ContainsKey(uid))
                _lapsed.Add(uid);
        }

        foreach (var uid in _lapsed)
        {
            RemComp<WGSurveyScopeComponent>(uid);
        }

        foreach (var (grid, range) in _scopes)
        {
            var scope = EnsureComp<WGSurveyScopeComponent>(grid);
            if (MathHelper.CloseTo(scope.Range, range))
                continue;

            scope.Range = range;
            Dirty(grid, scope);
        }
    }

    private static bool Running(ApcPowerReceiverComponent power, TransformComponent xform, out EntityUid grid)
    {
        grid = xform.GridUid ?? default;
        return xform.Anchored && power.Powered && xform.GridUid != null;
    }
}
