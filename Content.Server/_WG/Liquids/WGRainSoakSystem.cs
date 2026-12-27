using Content.Server._WG.GroundCover;
using Content.Shared._WG.WolfWeather;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Liquids;

/// <summary>
/// Rain rehydrates carp and animal cubes that lie loose in the open for a few seconds. Only dehydrated items are looked at,
/// and only while it rains somewhere.
/// </summary>
public sealed partial class WGRainSoakSystem : EntitySystem
{
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private ReactiveSystem _reactive = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGGroundCoverSystem _weather = default!;

    private static readonly ProtoId<ReagentPrototype> Water = "Water";
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    /// <summary>How long an item has to lie in the rain.</summary>
    public static readonly TimeSpan SoakTime = TimeSpan.FromSeconds(10);

    private readonly HashSet<EntityUid> _raining = new();
    private readonly List<EntityUid> _items = new();
    private TimeSpan _next;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_time.CurTime < _next)
            return;

        _next = _time.CurTime + Interval;
        _raining.Clear();
        var maps = EntityQueryEnumerator<WolfWeatherMapComponent>();
        while (maps.MoveNext(out var map, out _))
        {
            if (_weather.GetPrecipitation(map).Rain > 0f)
                _raining.Add(map);
        }

        DryCovered();
        if (_raining.Count == 0)
            return;

        // Listed first, as rehydrating one spawns a mob and takes its component off.
        _items.Clear();
        var items = EntityQueryEnumerator<RehydratableComponent, TransformComponent>();
        while (items.MoveNext(out var uid, out var item, out var xform))
        {
            if (item.CatalystPrototype == Water && Exposed(xform))
                _items.Add(uid);
        }

        foreach (var uid in _items)
        {
            if (!TryComp(uid, out WGRainSoakComponent? soak))
            {
                AddComp<WGRainSoakComponent>(uid).Since = _time.CurTime;
                continue;
            }

            if (_time.CurTime - soak.Since < SoakTime)
                continue;

            soak.Since = _time.CurTime;
            _reactive.DoEntityReaction(uid, new Solution(Water, 1), ReactionMethod.Touch);
        }
    }

    /// <summary>An item picked up, roofed over or left when the rain stopped has to soak anew.</summary>
    private void DryCovered()
    {
        var soaking = EntityQueryEnumerator<WGRainSoakComponent, TransformComponent>();
        while (soaking.MoveNext(out var uid, out _, out var xform))
        {
            if (!Exposed(xform))
                RemCompDeferred<WGRainSoakComponent>(uid);
        }
    }

    /// <summary>Whether something lies loose, in no container or hand, on a tile that is being rained on.</summary>
    private bool Exposed(TransformComponent xform)
    {
        return xform.MapUid is { } map
            && _raining.Contains(map)
            && xform.GridUid is { } grid
            && xform.ParentUid == grid
            && _turf.TryGetTileRef(xform.Coordinates, out var tile)
            && _weather.IsOpen(grid, tile.Value.GridIndices);
    }
}
