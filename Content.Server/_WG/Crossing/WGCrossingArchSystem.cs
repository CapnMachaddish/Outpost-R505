using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Bounds;
using Content.Server._WG.SideServer;
using Content.Server.EUI;
using Content.Server.Parallax;
using Content.Shared._WG.Planets;
using Content.Shared._WG.Shards;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Crossing;

/// <summary>
/// The arches on Wolfgate's planets. One stands on the open ground of each planet that Wolfden has a landing for, in another place
/// each round. Whoever walks into it is asked, and whoever comes from Wolfden comes out beside it.
/// </summary>
public sealed partial class WGCrossingArchSystem : EntitySystem
{
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private EuiManager _euis = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGCrossingSystem _crossing = default!;
    [Dependency] private WGSideServerManager _side = default!;

    /// <summary>The planets that have an arch. Each needs a landing on Wolfden (<c>wgDenLanding</c>).</summary>
    public static readonly ProtoId<WGPlanetSurfacePrototype>[] Planets = { "WGSurfaceAsclepiu", "WGSurfaceMerak" };

    private static readonly EntProtoId Arch = "WGCrossingArch";
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.25);

    /// <summary>How near to the arch somebody has to come to be asked, and how far they may have stepped back when they answer, in tiles.</summary>
    private const float Through = 0.8f;

    private const float Near = 3f;

    /// <summary>How far beside the arch people come out at most, and how many spots are tried for an arch.</summary>
    private const int Farthest = 8;

    private const int Tries = 256;

    /// <summary>How many things the question names that have to stay.</summary>
    private const int Named = 10;

    private readonly Dictionary<NetUserId, WGCrossingAskEui> _asked = new();

    /// <summary>Who has said no and hasn't walked off yet.</summary>
    private readonly HashSet<(NetUserId User, EntityUid Arch)> _stay = new();

    /// <summary>Where those were who left on this run. Whoever never gets over comes back to the same spot.</summary>
    private readonly Dictionary<NetUserId, MapCoordinates> _left = new();

    private TimeSpan _nextLook;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPlanetPreloadedEvent>(OnPreloaded);
        SubscribeLocalEvent<WGCrossingArchComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGCrossingArrivalEvent>(OnArrival);
        SubscribeLocalEvent<WGCrossingLeftEvent>(OnLeft);
        SubscribeLocalEvent<WGCrossingCameEvent>(OnCame);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            // To close one is a no, which goes on the list that is cleared next.
            _asked.Values.ToList().ForEach(question => question.Close());
            _asked.Clear();
            _stay.Clear();
            _left.Clear();
        });
    }

    #region Where it stands

    /// <summary>Once all of a planet's ground exists. An arch on a server that shares its database with nobody would never lead anywhere.</summary>
    private void OnPreloaded(ref WGPlanetPreloadedEvent args)
    {
        if (_side.Role != WGSideRole.Main)
            return;

        var networks = EntityQueryEnumerator<WGPlanetNetworkComponent>();
        while (networks.MoveNext(out var network))
        {
            if (network.GroundMap == args.Ground && Planets.Contains(network.Surface))
                PutUp(args.Ground, network.Surface);
        }
    }

    private void PutUp(EntityUid ground, string planet)
    {
        if (!TryComp<WGPlanetPoiComponent>(ground, out var sites) || !TryComp<BiomeComponent>(ground, out var biome) || !TryComp<MapGridComponent>(ground, out var grid)
            || sites.RoamerRadius <= sites.RoamerInner)
            return;

        var (inner, outer) = (sites.RoamerInner, sites.RoamerRadius);
        for (var i = 0; i < Tries; i++)
        {
            var tile = (sites.RoamerCentre + _random.NextAngle().ToVec() * MathF.Sqrt(_random.NextFloat(inner * inner, outer * outer))).Floored();
            // Open ground around it, away from sites and roads.
            if (!Around(1).Append(Vector2i.Zero).All(next => !_biome.WgIsPinned((ground, biome), tile + next) && !_biome.WgIsWater((ground, biome), tile + next) && IsFree((ground, grid), tile + next)))
                continue;

            Make(new EntityCoordinates(ground, Center(tile)), planet);
            Log.Info($"The arch on {planet} stands at {tile}.");
            return;
        }

        Log.Warning($"There is no open ground for an arch on {planet}, so nobody can go to Wolfden from there this round.");
    }

    /// <summary>Puts an arch of a planet somewhere.</summary>
    public EntityUid Make(EntityCoordinates where, string planet)
    {
        var arch = SpawnAttachedTo(Arch, where);
        Comp<WGCrossingArchComponent>(arch).Planet = planet;
        return arch;
    }

    private static Vector2 Center(Vector2i tile) => tile + new Vector2(0.5f, 0.5f);

    /// <summary>The tiles at a distance from another, in a square.</summary>
    private static IEnumerable<Vector2i> Around(int distance)
    {
        return Enumerable.Range(-distance, 2 * distance + 1)
            .SelectMany(x => Enumerable.Range(-distance, 2 * distance + 1).Select(y => new Vector2i(x, y)))
            .Where(tile => Math.Max(Math.Abs(tile.X), Math.Abs(tile.Y)) == distance);
    }

    private bool IsFree(Entity<MapGridComponent> ground, Vector2i tile)
    {
        return _maps.TryGetTileRef(ground, ground.Comp, tile, out var there) && !there.Tile.IsEmpty && !_turf.IsTileBlocked(ground, tile, CollisionGroup.MobMask);
    }

    #endregion

    #region Leaving

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextLook)
            return;

        _nextLook = _timing.CurTime + LookEvery;
        var arches = EntityQueryEnumerator<WGCrossingArchComponent, TransformComponent>();
        while (arches.MoveNext(out var uid, out var arch, out var xform))
        {
            var state = _crossing.Open ? WGGateState.Away : WGGateState.Dark;
            if (arch.State != state)
            {
                arch.State = state;
                _appearance.SetData(uid, WGGateVisuals.State, state);
                _lights.SetEnabled(uid, state == WGGateState.Away);
            }

            var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
            while (players.MoveNext(out var who, out var actor, out var at))
            {
                if (at.MapUid != xform.MapUid || HasComp<GhostComponent>(who))
                    continue;

                var far = (_transform.GetWorldPosition(at) - _transform.GetWorldPosition(xform)).Length();
                if (far > Near)
                    _stay.Remove((actor.PlayerSession.UserId, uid));
                else if (far <= Through && state == WGGateState.Away && !_stay.Contains((actor.PlayerSession.UserId, uid)))
                    Ask(actor.PlayerSession, who, (uid, arch));
            }
        }
    }

    /// <summary>What a player is being asked, for tests.</summary>
    internal WGCrossingAskEui? QuestionFor(NetUserId user) => _asked.GetValueOrDefault(user);

    private void Ask(ICommonSession player, EntityUid who, Entity<WGCrossingArchComponent> arch)
    {
        if (_asked.ContainsKey(player.UserId))
            return;

        if (_crossing.WhyNot(who) is { } reason)
        {
            _popup.PopupEntity(Loc.GetString(reason), who, who);
            _stay.Add((player.UserId, arch));
            return;
        }

        var text = Loc.GetString("wg-crossing-arch-text");
        var stays = _crossing.StaysBehind(who).ConvertAll(item => Name(item));
        if (stays.Count > 0)
        {
            var named = stays.Take(Named).ToList();
            if (stays.Count > Named)
                named.Add(Loc.GetString("wg-crossing-arch-more", ("count", stays.Count - Named)));
            text = $"{text}\n\n{Loc.GetString("wg-crossing-arch-stays", ("items", string.Join(", ", named)))}";
        }

        var question = new WGCrossingAskEui(Loc.GetString("wg-crossing-arch-title"), text, Loc.GetString("wg-crossing-arch-leave"), leave => Answer(player, who, arch, leave));
        _asked[player.UserId] = question;
        _euis.OpenEui(question, player);
    }

    private async void Answer(ICommonSession player, EntityUid who, Entity<WGCrossingArchComponent> arch, bool leave)
    {
        _asked.Remove(player.UserId);
        if (TerminatingOrDeleted(arch) || TerminatingOrDeleted(who) || player.AttachedEntity != who)
            return;

        // They aren't asked again before they have walked off.
        _stay.Add((player.UserId, arch));
        if (leave && _transform.InRange(Transform(who).Coordinates, Transform(arch).Coordinates, Near))
            await _crossing.Leave(who, arch.Comp.Planet);
    }

    private void OnExamined(Entity<WGCrossingArchComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.State == WGGateState.Away ? "wg-crossing-arch-open" : "wg-crossing-arch-dark"));
    }

    private void OnLeft(ref WGCrossingLeftEvent args)
    {
        if (_side.Role == WGSideRole.Main)
            _left[args.User] = args.From;
    }

    #endregion

    #region Arriving

    private void OnArrival(ref WGCrossingArrivalEvent args)
    {
        if (_side.Role != WGSideRole.Main || args.Where != null)
            return;

        if (args.Home && _left.TryGetValue(args.Player.UserId, out var left) && _maps.TryGetMap(left.MapId, out var map))
        {
            args.Where = new EntityCoordinates(map.Value, left.Position);
            return;
        }

        // Their planet's arch, or any that there is.
        var arches = new List<Entity<WGCrossingArchComponent>>();
        var query = EntityQueryEnumerator<WGCrossingArchComponent>();
        while (query.MoveNext(out var uid, out var arch))
        {
            arches.Add((uid, arch));
        }

        var planet = args.Planet;
        foreach (var arch in arches.OrderByDescending(one => one.Comp.Planet == planet))
        {
            if (Beside(arch) is not { } place)
                continue;

            args.Where = place;
            return;
        }
    }

    /// <summary>The nearest place beside an arch that somebody can stand on, without standing in it.</summary>
    private EntityCoordinates? Beside(EntityUid arch)
    {
        var xform = Transform(arch);
        if (xform.GridUid is not { } ground || !TryComp<MapGridComponent>(ground, out var grid))
            return null;

        var at = _maps.TileIndicesFor(ground, grid, xform.Coordinates);
        for (var distance = 2; distance <= Farthest; distance++)
        {
            foreach (var next in Around(distance).OrderBy(next => next.LengthSquared))
            {
                if (IsFree((ground, grid), at + next))
                    return _maps.GridTileToLocal(ground, grid, at + next);
            }
        }

        return null;
    }

    private void OnCame(ref WGCrossingCameEvent args)
    {
        if (_side.Role != WGSideRole.Main)
            return;

        _left.Remove(args.User);
        _popup.PopupEntity(Loc.GetString("wg-crossing-arch-back"), args.Body, args.Body, PopupType.Large);
    }

    #endregion
}
