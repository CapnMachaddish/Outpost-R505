using System.Linq;
using System.Numerics;
using Content.Server._WG.Crossing;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Load;
using Content.Shared._WG.Wolfden;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Wolfden.Landings;

/// <summary>
/// Keeps one landing zone for each planet: everybody who comes that way comes out in the same one, until the server has
/// restarted or nobody has been there for a long time. Then there is another.
/// </summary>
public sealed partial class WGDenLandingSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGShardLoadSystem _load = default!;
    [Dependency] private WGShardSystem _shards = default!;

    private static readonly EntProtoId Arch = "WGGateArrival";
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.5);

    /// <summary>How far from the middle a place to come out is looked for, in tiles.</summary>
    private const int Farthest = 20;

    /// <summary>The landing zones of this run. Those of the last are wild zones like any other, and go like them.</summary>
    private readonly Dictionary<ProtoId<WGDenLandingPrototype>, WGShard> _now = new();

    /// <summary>Players on their way, and where to.</summary>
    private readonly Dictionary<ICommonSession, ProtoId<WGDenLandingPrototype>> _bound = new();


    private TimeSpan _nextLook;
    private bool _enabled;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGDenCVars.Enabled, value => _enabled = value, true);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _now.Clear();
            _bound.Clear();
        });
        SubscribeLocalEvent<WGCrossingLeavingEvent>(OnLeaving);
        SubscribeLocalEvent<WGCrossingArrivalEvent>(OnArrival);
        SubscribeLocalEvent<WGCrossingCameEvent>(OnCame);
    }

    /// <summary>The landing zone of a planet, made or woken if need be. Null if the server has too much to do for a new one.</summary>
    public WGShard? Ready(ProtoId<WGDenLandingPrototype> landing)
    {
        if (!_enabled || !_shards.Ready || !_shards.Listed)
            return null;

        if (_now.TryGetValue(landing, out var there) && _shards.TryGetShard(there.Id, out var known) && known == there
            && there is { Goal: not WGShardGoal.Gone } and not { State: WGShardState.Stored, Fault: not null })
        {
            _shards.Wake(there);
            return there;
        }

        var kind = _proto.Index(landing).Kind;
        if (!_load.MayMake(kind))
            return null;

        return _now[landing] = _shards.Create(kind, _random.Next(1, int.MaxValue));
    }

    /// <summary>Their body keeps where they were, as the server may have restarted before they turn round.</summary>
    private void OnLeaving(ref WGCrossingLeavingEvent args)
    {
        if (!_enabled || !_maps.TryGetMap(args.From.MapId, out var map) || !_shards.TryGetShard(map.Value, out var zone))
            return;

        var spot = EnsureComp<WGDenSpotComponent>(args.Body);
        spot.Zone = zone.Id;
        spot.At = args.From.Position;
    }

    /// <summary>Whoever comes from Wolfgate comes out in the landing zone of the planet they left.</summary>
    private void OnArrival(ref WGCrossingArrivalEvent args)
    {
        if (!_enabled || args.Where != null)
            return;

        // Right after a start nobody knows yet which zones there are.
        if (!_shards.Ready || !_shards.Listed)
            return;

        if (args.Home && TryComp<WGDenSpotComponent>(args.Body, out var spot) && _shards.TryGetShard(spot.Zone, out var zone)
            && zone is { Goal: not WGShardGoal.Gone } and not { State: WGShardState.Stored, Fault: not null })
        {
            _shards.Wake(zone);
            if (_shards.IsOpen(zone))
                args.Where = new EntityCoordinates(zone.Map!.Value, spot.At);
            return;
        }

        // A planet without a landing zone may have been one that had one when they left.
        var planet = args.Planet;
        var landings = _proto.EnumeratePrototypes<WGDenLandingPrototype>().OrderBy(one => one.ID, StringComparer.Ordinal).ToList();
        if ((landings.Find(one => one.Planet.Id == planet) ?? landings.FirstOrDefault()) is { } landing
            && Ready(landing.ID) is { } there && _shards.IsOpen(there))
            args.Where = Arrival(there.Map!.Value, landing.ID);
    }

    private void OnCame(ref WGCrossingCameEvent args)
    {
        RemComp<WGDenSpotComponent>(args.Body);
        if (!args.Home && Transform(args.Body).MapUid is { } map && TryComp<WGDenLandingComponent>(map, out var landing))
            Welcome(args.Body, landing.Landing);
    }

    private void Welcome(EntityUid who, ProtoId<WGDenLandingPrototype> landing)
    {
        _popup.PopupEntity(Loc.GetString("wg-den-landing-arrived", ("planet", Loc.GetString(_proto.Index(landing).Name))), who, who, PopupType.Large);
    }

    /// <summary>Sends a player to the landing zone of a planet as soon as it is there. False if it can't be.</summary>
    public bool Send(ICommonSession player, ProtoId<WGDenLandingPrototype> landing)
    {
        if (!CanGo(player, out _) || Ready(landing) == null)
            return false;

        _bound[player] = landing;
        return true;
    }

    private bool CanGo(ICommonSession player, out EntityUid who)
    {
        who = player.AttachedEntity ?? default;
        return player.Status != SessionStatus.Disconnected && who.IsValid() && !HasComp<GhostComponent>(who);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_bound.Count == 0 || _timing.CurTime < _nextLook)
            return;

        _nextLook = _timing.CurTime + LookEvery;
        foreach (var (player, landing) in _bound.ToList())
        {
            if (!CanGo(player, out var who))
            {
                _bound.Remove(player);
                continue;
            }

            if (Ready(landing) is not { } zone || !_shards.IsOpen(zone) || zone.Map is not { } map)
                continue;

            if (Transform(who).MapUid != map && !_shards.Cross(who, zone, Arrival(map, landing)))
                continue;

            _bound.Remove(player);
            Welcome(who, landing);
        }
    }

    /// <summary>Where people come out. A dark arch marks it from the first time on. Arches aren't saved, so after a load it is put up again.</summary>
    private EntityCoordinates Arrival(EntityUid map, ProtoId<WGDenLandingPrototype> landing)
    {
        if (!TryComp<WGDenLandingComponent>(map, out var known))
        {
            known = AddComp<WGDenLandingComponent>(map);
            known.Landing = landing;
            known.Arrival = FreeTile(map);
        }

        if (known.Arch is not { } arch || TerminatingOrDeleted(arch))
            known.Arch = SpawnAttachedTo(Arch, Center(map, known.Arrival));

        return Center(map, known.Arrival);
    }

    private static EntityCoordinates Center(EntityUid map, Vector2i tile) => new(map, tile + new Vector2(0.5f, 0.5f));

    /// <summary>The nearest tile to the middle that somebody can stand on, with room on all sides if there is any such.</summary>
    private Vector2i FreeTile(EntityUid map)
    {
        var grid = Comp<MapGridComponent>(map);
        var tiles = Enumerable.Range(-Farthest, 2 * Farthest + 1)
            .SelectMany(x => Enumerable.Range(-Farthest, 2 * Farthest + 1).Select(y => new Vector2i(x, y)))
            .OrderBy(tile => tile.LengthSquared)
            .ToList();
        var free = tiles.Where(IsFree).ToHashSet();
        return tiles.Where(free.Contains).OrderByDescending(tile => Around.All(next => free.Contains(tile + next))).ThenBy(tile => tile.LengthSquared).FirstOrDefault();

        bool IsFree(Vector2i tile) => _maps.TryGetTileRef(map, grid, tile, out var there) && !there.Tile.IsEmpty && !_turf.IsTileBlocked(map, tile, CollisionGroup.MobMask);
    }

    private static readonly Vector2i[] Around = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };
}
