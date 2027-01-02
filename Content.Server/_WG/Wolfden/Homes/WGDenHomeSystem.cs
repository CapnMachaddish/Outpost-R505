using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Shapes;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Load;
using Content.Server.Popups;
using Content.Shared._WG.Wolfden;
using Content.Shared.Ghost;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Wolfden.Homes;

/// <summary>
/// Homes: a zone for each player that stays as they leave it. Whoever walks over the edge of the hub comes to theirs, which
/// is made the first time.
/// </summary>
public sealed partial class WGDenHomeSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGDenSystem _den = default!;
    [Dependency] private WGShardLoadSystem _load = default!;
    [Dependency] private WGShardSystem _shards = default!;

    public static readonly ProtoId<WGShardKindPrototype> HomeKind = "WGShardHome";

    /// <summary>How near the edge of the hub a home is made ready, and how near one walks over it, in tiles.</summary>
    private const int Near = 16;
    private const int Over = 3;

    /// <summary>Where one comes to stand at home: in the core, which is always land, by the fire.</summary>
    private static readonly Vector2 Arrival = new(0.5f, -2.5f);

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.5);

    /// <summary>How long after somebody was told something at the edge they are told again.</summary>
    private static readonly TimeSpan SayAgain = TimeSpan.FromSeconds(20);

    /// <summary>What is noted of each home, by what was noted, so that it is only read when it has changed.</summary>
    private readonly Dictionary<WGShard, (string Note, WGDenHome? Home)> _read = new();
    private readonly Dictionary<NetUserId, TimeSpan> _told = new();
    private TimeSpan _nextLook;
    private bool _enabled;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGDenCVars.Enabled, value => _enabled = value, true);
        SubscribeLocalEvent<WGShardCrossedEvent>(OnCrossed);
        InitializePeople();
    }

    /// <summary>What a zone is as a home, if it is one.</summary>
    public bool TryGetHome(WGShard shard, [NotNullWhen(true)] out WGDenHome? home)
    {
        home = null;
        if (shard.Kind != HomeKind)
            return false;

        if (!_read.TryGetValue(shard, out var known) || known.Note != shard.Note)
            _read[shard] = known = (shard.Note, WGDenHome.Read(shard.Note));

        home = known.Home;
        return home != null;
    }

    /// <summary>A player's own home, on disk or not. Null if they have none yet.</summary>
    public WGShard? HomeOf(NetUserId user)
    {
        return _shards.Shards.Where(shard => shard.Goal != WGShardGoal.Gone && TryGetHome(shard, out var home) && !home.Shared && home.Owner == user.UserId)
            .MaxBy(shard => TryGetHome(shard, out var home) ? home.Visited : default);
    }

    /// <summary>The shapes of land there is everything for.</summary>
    public List<WGLandShapePrototype> Shapes()
    {
        var around = _proto.EnumeratePrototypes<WGDenOutsidePrototype>().Select(one => one.Outside).ToHashSet();
        return _proto.EnumeratePrototypes<WGLandShapePrototype>().Where(shape => around.Contains(shape.Outside)).OrderBy(shape => shape.ID, StringComparer.Ordinal).ToList();
    }

    /// <summary>What the land of a home that is being made has to look like.</summary>
    public (WGShardKindPrototype Kind, WGLandShapePrototype Shape) ShapeOf(int seed)
    {
        var wanted = _shards.Shards.Where(shard => shard.Kind == HomeKind && shard.Seed == seed).Select(shard => TryGetHome(shard, out var home) ? home.Shape : null).FirstOrDefault();
        return (_proto.Index(HomeKind), Shape(wanted, seed));
    }

    /// <summary>A shape by its ID, or one by the number if there is none like that any more.</summary>
    public WGLandShapePrototype Shape(string? id, int seed)
    {
        var shapes = Shapes();
        return shapes.Find(shape => shape.ID == id) ?? shapes[new Random(seed).Next(shapes.Count)];
    }

    /// <summary>Makes a home for a player. Null if the server has too much to do for a new one, or isn't ready.</summary>
    /// <param name="shared">The name of a home for several. Left empty, it is the player's own.</param>
    public WGShard? Settle(NetUserId user, ProtoId<WGLandShapePrototype>? shape = null, string? shared = null)
    {
        if (!_enabled || !_shards.Ready || !_shards.Listed || !_load.MayMake(HomeKind))
            return null;

        var name = _players.TryGetSessionById(user, out var session) ? session.Name : "";
        var made = new WGDenHome { Owner = user.UserId, OwnerName = name, Shared = shared != null, Name = shared ?? "", Shape = shape?.Id ?? _random.Pick(Shapes()).ID, Due = NextDue(), Visited = DateTime.UtcNow };
        var shard = _shards.Create(HomeKind, _random.Next(1, int.MaxValue), made.Write());
        Log.Info($"A new home for {user}: {shard}, {made.Shape}.");
        ShowAnew();
        return shard;
    }

    private void OnCrossed(ref WGShardCrossedEvent args)
    {
        if (!TryGetHome(args.To, out var home))
            return;

        var name = TryComp<ActorComponent>(args.Who, out var actor) && actor.PlayerSession.UserId == home.Owner ? actor.PlayerSession.Name : home.OwnerName;
        _shards.SetNote(args.To, (home with { Visited = DateTime.UtcNow, OwnerName = name }).Write());
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_enabled || _timing.CurTime < _nextLook)
            return;

        _nextLook = _timing.CurTime + LookEvery;
        foreach (var gone in _read.Keys.Where(shard => shard.State == WGShardState.Gone).ToList())
        {
            _read.Remove(gone);
            _chosen.Remove(gone);
            if (_asking.Remove(gone, out var eui))
                eui.Withdraw();
        }

        if (_den.HubMap is not { } hub || !_shards.TryGetShard(hub, out var hubShard))
            return;

        var half = _shards.HalfSize(hubShard);
        var walkers = new List<(EntityUid Who, ICommonSession Player, int Left)>();
        var query = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var actor, out var xform))
        {
            if (xform.MapUid != hub || HasComp<GhostComponent>(uid))
                continue;

            var at = _transform.GetWorldPosition(uid);
            var left = half - (int) MathF.Ceiling(MathF.Max(MathF.Abs(at.X), MathF.Abs(at.Y)));
            if (left <= Near)
                walkers.Add((uid, actor.PlayerSession, left));
        }

        foreach (var (who, player, left) in walkers)
        {
            // Somebody who is carried may have gone home with the one who carries them just now.
            if (!TerminatingOrDeleted(who) && Transform(who).MapUid == hub)
                LeadHome(who, player, left <= Over);
        }
    }

    /// <summary>Makes somebody's home ready, and takes them there once they are over the edge.</summary>
    private void LeadHome(EntityUid who, ICommonSession player, bool over)
    {
        var home = HeadOf(player.UserId);
        if (home == null && (home = Settle(player.UserId)) == null)
        {
            if (over)
                Tell(who, player, "wg-den-home-none");
            return;
        }

        if (home is { State: WGShardState.Stored, Fault: null })
            _shards.Wake(home);

        var renews = MakeAnewIfDue(home, player);
        if (!over)
            return;

        if (renews)
        {
            Tell(who, player, "wg-den-home-changes");
            return;
        }

        if (home.Map is { } map && _shards.IsOpen(home) && _shards.Cross(who, home, new EntityCoordinates(map, Arrival)))
        {
            _told.Remove(player.UserId);
            return;
        }

        Tell(who, player, home is { State: WGShardState.Stored, Fault: not null } ? "wg-den-home-broken" : "wg-den-home-wait");
    }

    private void Tell(EntityUid who, ICommonSession player, LocId text)
    {
        if (_told.TryGetValue(player.UserId, out var last) && _timing.CurTime - last < SayAgain)
            return;

        _told[player.UserId] = _timing.CurTime;
        _popup.PopupEntity(Loc.GetString(text), who, who);
    }
}
