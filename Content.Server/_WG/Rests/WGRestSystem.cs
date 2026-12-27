using System.Numerics;
using Content.Server._WG.Lattice;
using Content.Server.Shuttles.Events;
using Content.Shared._WG.CodaSong;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Rests;
using Content.Shared.GameTicking;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Rests;

/// <summary>
/// Rests: patches of the Coda that hold still. Each is a secondary Lattice anchor with no station; this places them and
/// says where they are.
/// </summary>
public sealed partial class WGRestSystem : EntitySystem
{
    public const string RestPrototype = "WGRest";

    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGLatticeSystem _lattice = default!;

    /// <summary>How far from the sector's centre a Rest may lie, in metres.</summary>
    private const float MinDistance = 82000f;
    private const float MaxDistance = 118000f;

    /// <summary>How far a Rest keeps from any grid, and from another Rest.</summary>
    private const float Clearance = 5000f;
    private const float Apart = 20000f;

    private readonly HashSet<EntityUid> _settled = new();

    /// <summary>How many times each unsettled map has been tried, and how many it gets.</summary>
    private readonly Dictionary<EntityUid, int> _placeTries = new();
    private const int PlaceTries = 6;
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _settled.Clear();
            _placeTries.Clear();
            _unbuildable.Clear();
            _sung.Clear();
        });
        // Broadcast, not directed, so it sits alongside the Lattice's and the Planets module's handlers.
        SubscribeLocalEvent<ConsoleFTLAttemptEvent>(OnPocketFtlAttempt);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        UpdateRifts(now);
        if (now < _next)
            return;

        _next = now + TimeSpan.FromSeconds(10);
        if (_config.GetCVar(WGRestCVars.Count) <= 0)
            return;

        var fields = EntityQueryEnumerator<WGLatticeFieldComponent>();
        while (fields.MoveNext(out var map, out var field))
        {
            // Once its anchors stand: before that every point reads as the Coda.
            if (field.Anchors.Count == 0 || _settled.Contains(map))
                continue;

            PlaceMissing(map);
            var tries = _placeTries[map] = _placeTries.GetValueOrDefault(map) + 1;
            if (tries >= PlaceTries || RestsOn(map).Count >= _config.GetCVar(WGRestCVars.Count))
                _settled.Add(map);
        }
    }

    /// <summary>Whether a map has been given its own Rests.</summary>
    public bool Settled(EntityUid map)
    {
        return _settled.Contains(map);
    }

    /// <summary>
    /// Every Rest on a map: where it is and how far its calm reaches. Kept ones, which something lives in, are left
    /// out unless asked for.
    /// </summary>
    public List<(EntityUid Uid, Vector2 Position, float Radius)> RestsOn(EntityUid map, bool kept = false)
    {
        var found = new List<(EntityUid, Vector2, float)>();
        var rests = EntityQueryEnumerator<WGRestComponent, TransformComponent>();
        while (rests.MoveNext(out var uid, out var rest, out var xform))
        {
            if (xform.MapUid == map && (kept || !rest.Kept))
                found.Add((uid, _transform.GetWorldPosition(xform), rest.Radius));
        }

        return found;
    }

    /// <summary>The Rest a point lies in, if any, kept or not.</summary>
    public EntityUid? RestAt(EntityUid map, Vector2 point)
    {
        foreach (var (uid, position, radius) in RestsOn(map, true))
        {
            if ((position - point).Length() <= radius)
                return uid;
        }

        return null;
    }

    /// <summary>The nearest Rest to a point on a map, if it has one.</summary>
    public (EntityUid Uid, Vector2 Position, float Radius)? Nearest(EntityUid map, Vector2 point)
    {
        (EntityUid, Vector2 Position, float)? best = null;
        foreach (var rest in RestsOn(map))
        {
            if (best == null || (rest.Position - point).LengthSquared() < (best.Value.Position - point).LengthSquared())
                best = rest;
        }

        return best;
    }

    /// <summary>Places Rests on a map until it has as many as the server asks for; returns how many it added.</summary>
    public int PlaceMissing(EntityUid map)
    {
        var added = 0;
        for (var have = RestsOn(map).Count; have < _config.GetCVar(WGRestCVars.Count); have++)
        {
            if (!TryPlace(map, out _))
                break;

            added++;
        }

        return added;
    }

    /// <summary>Places a Rest on a random bearing in the Coda, clear of every grid and well apart from the others.</summary>
    public bool TryPlace(EntityUid map, out EntityUid rest)
    {
        return TryPlace(map, MinDistance, MaxDistance, out rest);
    }

    /// <summary>
    /// Places a Rest on a random bearing between two distances from the sector's middle, clear of every grid and well
    /// apart from every other Rest; of a given kind and kept, if asked.
    /// </summary>
    public bool TryPlace(EntityUid map, float nearest, float farthest, out EntityUid rest,
        ProtoId<WGPocketPrototype>? kind = null, bool kept = false)
    {
        rest = default;
        if (!TryComp<WGLatticeFieldComponent>(map, out var field) || !_proto.TryIndex(field.Profile, out var profile))
            return false;

        var others = RestsOn(map, true);
        for (var attempt = 0; attempt < 40; attempt++)
        {
            var position = _random.NextAngle().ToVec() * _random.NextFloat(nearest, farthest);
            if (_lattice.Locate(map, position).Band < profile.HazardBand || !Clear(map, position, others))
                continue;

            rest = PlaceAt(map, position, kind, kept);
            return true;
        }

        Log.Warning($"Found no clear place for a Rest on {ToPrettyString(map)}.");
        return false;
    }

    /// <summary>
    /// Makes a Rest at a point of a map, wherever that is. Its pocket is rolled unless a kind is given; a kept one is
    /// something's own and not counted among the map's.
    /// </summary>
    public EntityUid PlaceAt(EntityUid map, Vector2 position, ProtoId<WGPocketPrototype>? kind = null, bool kept = false)
    {
        // On the map itself, never a grid that happens to be there.
        var rest = SpawnAttachedTo(RestPrototype, new EntityCoordinates(map, position));
        var radius = Reach(map, rest);
        var comp = Comp<WGRestComponent>(rest);
        comp.Radius = radius;
        comp.Kept = kept;
        comp.Kind = kind ?? (PickPocket(rest) is { } rolled ? new ProtoId<WGPocketPrototype>(rolled.ID) : (ProtoId<WGPocketPrototype>?) null);
        if (TryComp<WGSongSourceComponent>(rest, out var song))
        {
            song.Range = radius;
            Dirty(rest, song);
        }

        OpenRift(new MapCoordinates(position, Transform(rest).MapID), rest, false);
        Log.Info($"A Rest was placed at {position} on {ToPrettyString(map)}, holding {radius:0} m, on {comp.Kind?.Id ?? "no pocket"}.");
        return rest;
    }

    /// <summary>How far a Rest's own hold keeps a point out of the Coda's hazard band, by the field's own sum.</summary>
    private float Reach(EntityUid map, EntityUid rest)
    {
        if (!TryComp<WGLatticeAnchorComponent>(rest, out var anchor) || !TryComp<WGLatticeFieldComponent>(map, out var field)
            || !_proto.TryIndex(field.Profile, out var profile) || profile.HazardBand < 1
            || profile.HazardBand > field.Thresholds.Count)
            return 0f;

        // The hazard band begins where the field falls below this; the well alone holds above it out to here.
        var threshold = field.Thresholds[profile.HazardBand - 1];
        var peak = anchor.Strength * WGLatticeMath.LocalPeak;
        if (threshold <= 0f || peak <= threshold)
            return 0f;

        return profile.Reach * WGLatticeMath.LocalReachShare * MathF.Pow(peak / threshold - 1f, 0.25f);
    }

    private bool Clear(EntityUid map, Vector2 position, List<(EntityUid Uid, Vector2 Position, float Radius)> others)
    {
        foreach (var other in others)
        {
            if ((other.Position - position).Length() < Apart)
                return false;
        }

        var grids = EntityQueryEnumerator<MapGridComponent, TransformComponent>();
        while (grids.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid == map && (_transform.GetWorldPosition(xform) - position).Length() < Clearance)
                return false;
        }

        return true;
    }
}
