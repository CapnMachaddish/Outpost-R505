using System.Numerics;
using Content.Server._WG.Cyborgs;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.ShipShields;
using Content.Server.Shuttles.Events;
using Content.Shared._WG.HelmLink;
using Content.Shared._WG.ShipBody;
using Content.Shared.Atmos;
using Content.Shared.Mobs.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.ShipBody;

/// <summary>
/// What a ship does by itself. It answers events, and once a second looks over the few ships somebody is; a ship with no mind in it costs
/// nothing. Breath is one number on the ship that every client keeps time by.
/// </summary>
public sealed partial class WGShipBodySystem
{
    private static readonly ProtoId<WGShipGesturePrototype> Flinch = "WGGestureFlinch";
    private static readonly ProtoId<WGShipGesturePrototype> Clench = "WGGestureClench";
    private static readonly ProtoId<WGShipGesturePrototype> Goosebumps = "WGGestureGoosebumps";
    private static readonly ProtoId<WGShipGesturePrototype> Fever = "WGGestureFever";
    private static readonly ProtoId<WGShipGesturePrototype> Purr = "WGGesturePurr";
    private static readonly ProtoId<WGShipGesturePrototype> EarsUp = "WGGestureEarsUp";
    private static readonly ProtoId<WGShipGesturePrototype> Waking = "WGGestureWaking";
    private static readonly ProtoId<WGShipGesturePrototype> Sleep = "WGGestureSleep";
    private static readonly ProtoId<WGShipGesturePrototype> LastBreath = "WGGestureLastBreath";
    private static readonly ProtoId<WGShipGesturePrototype> Brace = "WGGestureBrace";
    private static readonly ProtoId<WGShipGesturePrototype> BreatheOut = "WGGestureBreatheOut";

    /// <summary>Seconds a breath takes: at rest, just after a hit, and when the ship's player has gone quiet.</summary>
    public const float CalmBreath = 6f;
    public const float FastBreath = 3.5f;
    public const float SlowBreath = 9f;

    private static readonly TimeSpan LookInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Drowsy = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Fight = TimeSpan.FromSeconds(30);

    /// <summary>The least time between two flinches, and how soon after one another two hits leave the side clenched.</summary>
    private static readonly TimeSpan FlinchGap = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ClenchGap = TimeSpan.FromSeconds(8);

    /// <summary>The least damage to a shield that is felt.</summary>
    private const float HeavyShieldHit = 50f;

    /// <summary>A mind gone for less than this hasn't left, and doesn't wake the ship again when it is back.</summary>
    private static readonly TimeSpan SleepAfter = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan GoosebumpGap = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan FeverGap = TimeSpan.FromSeconds(20);

    /// <summary>How often rooms are looked at for company, how many make company, and how long until the hull purrs.</summary>
    private static readonly TimeSpan CompanyInterval = TimeSpan.FromSeconds(30);
    private const int Company = 3;
    private static readonly TimeSpan PurrAfter = TimeSpan.FromMinutes(5);

    private TimeSpan _nextLook;
    private TimeSpan _nextCompany;

    // Scratch, filled once a look.
    private readonly List<(EntityUid Being, EntityUid Ship, EntityUid View, bool Linked, ICommonSession Session)> _live = new();
    private readonly Dictionary<EntityUid, List<EntityUid>> _aboard = new();
    private readonly List<EntityUid> _gone = new();

    private void InitializeReflexes()
    {
        SubscribeLocalEvent<WGCrewHullHitEvent>(OnHullHit);
        SubscribeLocalEvent<WGShipShieldAttackedEvent>(OnShieldHit);
        SubscribeLocalEvent<DockEvent>(OnDock);
        SubscribeLocalEvent<FTLStartedEvent>(OnJumpStarted);
        SubscribeLocalEvent<FTLCompletedEvent>(OnJumpCompleted);
    }

    private void UpdateReflexes()
    {
        if (_timing.CurTime < _nextLook)
            return;

        _nextLook = _timing.CurTime + LookInterval;
        Look();
    }

    /// <summary>Looks over every ship somebody is, as the timer does.</summary>
    public void Look()
    {
        ReleaseGone();
        FindMinds();
        foreach (var (being, uid, view, linked, session) in _live)
        {
            if (TryComp<MapGridComponent>(uid, out var grid))
                LookAt((uid, grid), being, view, linked, session);
        }

        _gone.Clear();
        var query = EntityQueryEnumerator<WGShipBodyComponent, WGShipMindComponent>();
        while (query.MoveNext(out var uid, out var body, out var mind))
        {
            if ((body.Awake || mind.StillAwake) && !_aboard.ContainsKey(uid))
                _gone.Add(uid);
        }

        foreach (var uid in _gone)
        {
            if (TryComp<MapGridComponent>(uid, out var grid))
                FallAsleep((uid, grid));
        }

        if (_live.Count == 0 || _timing.CurTime < _nextCompany)
            return;

        _nextCompany = _timing.CurTime + CompanyInterval;
        LookForCompany();
    }

    /// <summary>Lists each ship with a player in it, one for each ship.</summary>
    private void FindMinds()
    {
        _live.Clear();
        _aboard.Clear();
        if (!_cfg.GetCVar(WGShipBodyCVars.Enabled))
            return;

        var ais = EntityQueryEnumerator<StationAiHeldComponent>();
        while (ais.MoveNext(out var ai, out _))
        {
            AddMind(ai);
        }

        var pilots = EntityQueryEnumerator<WGHelmLinkComponent>();
        while (pilots.MoveNext(out var pilot, out _))
        {
            AddMind(pilot);
        }
    }

    private void AddMind(EntityUid being)
    {
        if (TryComp<ActorComponent>(being, out var actor)
            && TryGetBody(being, out var ship, out var view, out var linked)
            && _aboard.TryAdd(ship, new List<EntityUid>()))
            _live.Add((being, ship.Owner, view, linked, actor.PlayerSession));
    }

    private void LookAt(Entity<MapGridComponent> ship, EntityUid being, EntityUid view, bool linked, ICommonSession session)
    {
        var now = _timing.CurTime;
        var (body, mind) = Wake(ship);
        var woke = mind.Being == null && !linked && (mind.User != session.UserId || !mind.StillAwake);
        if (mind.Being != being)
            mind.LastActive = now;

        mind.Being = being;
        mind.Linked = linked;
        mind.User = session.UserId;
        mind.LastThere = now;
        mind.StillAwake = !linked;
        mind.Core = null;
        if (!linked && _stationAi.TryGetCore(being, out var core))
        {
            mind.Core = core.Owner;
            mind.CorePlace = PlaceOf(ship, core.Owner);
        }

        var looks = PlaceOf(ship, view);
        if ((looks - mind.LastView).LengthSquared() > 0.25f)
        {
            mind.LastView = looks;
            mind.LastActive = now;
        }

        if (body.Comp.Mood != null && now >= mind.MoodEnd)
            EndMood((body.Owner, body.Comp));

        if (mind.Shushed.RemoveAll(room => now >= room.Until) > 0)
            ShowQuiet(body, mind);

        // Somebody a gesture follows may have walked into a shushed room.
        if (mind.Playing.Count > 0 && (mind.Shushed.Count > 0 || now < mind.ShushedUntil))
            StopShushed(ship, mind);

        var breath = linked || !MovesByItself(body.Comp) || now < mind.ShushedUntil ? 0f
            : now < mind.LastHit + Fight ? FastBreath
            : now - mind.LastActive > Drowsy ? SlowBreath
            : CalmBreath;
        if (body.Comp.Breath != breath)
        {
            body.Comp.Breath = breath;
            Dirty(body);
        }

        if (woke)
            Reflex(ship, Waking, mind.CorePlace);

        if (linked || breath == 0f)
            return;

        // The AI is told of both already: its core stands in the cold, and its alarms name the fire.
        if (now >= mind.NextGoosebumps
            && _atmos.GetTileMixture(ship.Owner, Transform(ship).MapUid, Tile(ship, mind.CorePlace)) is { Temperature: < Atmospherics.T0C, Pressure: > 1f })
        {
            mind.NextGoosebumps = now + GoosebumpGap;
            Reflex(ship, Goosebumps, mind.CorePlace);
        }

        if (now >= mind.NextFever && TryComp<WGAiAlarmsComponent>(being, out var alarms) && alarms.Ship == ship.Owner && alarms.Burning.Count > 0)
        {
            mind.NextFever = now + FeverGap;
            Reflex(ship, Fever, _map.GridTileToLocal(ship, ship.Comp, alarms.Burning[0]).Position);
        }
    }

    /// <summary>
    /// Ends what a ship does once nobody is it. A core that was destroyed plays the last breath at once; a mind that only left lets the
    /// ship sleep after a while, so one that drops its connection doesn't.
    /// </summary>
    private void FallAsleep(Entity<MapGridComponent> ship)
    {
        var body = Comp<WGShipBodyComponent>(ship);
        var mind = Comp<WGShipMindComponent>(ship);
        if (body.Awake)
        {
            body.Awake = false;
            body.Breath = 0f;
            body.Mood = null;
            Dirty(ship, body);
            mind.Being = null;
            mind.TogetherSince = null;
        }

        if (!mind.StillAwake)
            return;

        if (mind.Core is { } core && TerminatingOrDeleted(core))
        {
            mind.StillAwake = false;
            mind.Core = null;
            Reflex(ship, LastBreath, mind.CorePlace);
        }
        else if (_timing.CurTime - mind.LastThere >= SleepAfter)
        {
            mind.StillAwake = false;
            Reflex(ship, Sleep, mind.CorePlace);
        }
    }

    /// <summary>The hull purrs once enough people have shared a room for a while. An AI that can't see the room isn't sent it.</summary>
    private void LookForCompany()
    {
        var people = EntityQueryEnumerator<ActorComponent, MobStateComponent, TransformComponent>();
        while (people.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (xform.GridUid is { } grid && _aboard.TryGetValue(grid, out var aboard) && !_containers.IsEntityInContainer(uid) && !_mobState.IsIncapacitated(uid))
                aboard.Add(uid);
        }

        var now = _timing.CurTime;
        foreach (var (being, uid, _, linked, _) in _live)
        {
            if (linked || !TryComp<MapGridComponent>(uid, out var grid) || !TryComp<WGShipMindComponent>(uid, out var mind))
                continue;

            var ship = new Entity<MapGridComponent>(uid, grid);
            if (FindCompany(ship, mind, _aboard[uid]) is not { } tile || now < mind.LastHit + PurrAfter)
            {
                mind.TogetherSince = null;
                continue;
            }

            mind.TogetherAt = tile;
            mind.TogetherSince ??= now;
            if (now - mind.TogetherSince < PurrAfter)
                continue;

            mind.TogetherSince = now;
            var place = _map.GridTileToLocal(ship, grid, tile).Position;
            Reflex(ship, Purr, place, except: Sees(ship, place) ? null : being);
        }
    }

    /// <summary>A tile of a room with company in it: the room they were in before if they still are.</summary>
    private Vector2i? FindCompany(Entity<MapGridComponent> ship, WGShipMindComponent mind, List<EntityUid> aboard)
    {
        if (aboard.Count < Company)
            return null;

        var tiles = new List<Vector2i>();
        foreach (var person in aboard)
        {
            tiles.Add(TileOf(ship, person));
        }

        if (mind.TogetherSince != null)
            tiles.Insert(0, mind.TogetherAt);

        var seen = new HashSet<Vector2i>();
        foreach (var tile in tiles)
        {
            if (seen.Contains(tile))
                continue;

            var room = Read(ship, tile, 0, RoomTiles).Floor;
            seen.UnionWith(room);
            var count = 0;
            foreach (var person in aboard)
            {
                if (room.Contains(TileOf(ship, person)))
                    count++;
            }

            if (count < Company)
                continue;

            // Another room than before starts over.
            if (mind.TogetherSince != null && !room.Contains(mind.TogetherAt))
                mind.TogetherSince = null;

            return tile;
        }

        return null;
    }

    private void OnHullHit(ref WGCrewHullHitEvent args) => Hit(args.Grid, args.AttackerGrid);

    private void OnShieldHit(ref WGShipShieldAttackedEvent args)
    {
        if (args.Damage >= HeavyShieldHit)
            Hit(args.Grid, args.AttackerGrid);
    }

    /// <summary>A ship somebody is flinches on the side it was hit from, and stays clenched there when hits follow each other.</summary>
    private void Hit(EntityUid uid, EntityUid attacker)
    {
        if (!TryComp<WGShipMindComponent>(uid, out var mind) || mind.Being == null)
            return;

        var now = _timing.CurTime;
        var again = now < mind.LastHit + ClenchGap;
        mind.LastHit = now;

        // With its reflexes off the ship keeps its mood too.
        if (!TryComp<WGShipBodyComponent>(uid, out var body) || !MovesByItself(body))
            return;

        if (now < mind.NextFlinch || TerminatingOrDeleted(attacker) || !TryComp<MapGridComponent>(uid, out var grid))
            return;

        mind.NextFlinch = now + FlinchGap;
        EndMood(uid);
        var from = Vector2.Transform(_transform.GetWorldPosition(attacker), _transform.GetInvWorldMatrix(uid));
        Reflex((uid, grid), again ? Clench : Flinch, grid.LocalAABB.Center, HullSide(grid.LocalAABB, from));
    }

    /// <summary>
    /// Which of the four sides of a hull faces a place. That is all anybody aboard is sent of an attacker, who may be cloaked: no distance
    /// and no bearing.
    /// </summary>
    public static Vector2 HullSide(Box2 hull, Vector2 from)
    {
        var way = from - hull.Center;
        var x = way.X / MathF.Max(1f, hull.Width);
        var y = way.Y / MathF.Max(1f, hull.Height);
        return MathF.Abs(x) >= MathF.Abs(y) ? new Vector2(x < 0f ? -1f : 1f, 0f) : new Vector2(0f, y < 0f ? -1f : 1f);
    }

    private void OnDock(DockEvent args)
    {
        PrickUp(args.DockB.DockedWith);
        PrickUp(args.DockA.DockedWith);
    }

    /// <summary>The lamps by a lock brighten when something docks there.</summary>
    private void PrickUp(EntityUid? dock)
    {
        if (dock is { } uid && !TerminatingOrDeleted(uid) && Transform(uid).GridUid is { } grid && IsAwake(grid, out var ship))
            Reflex(ship, EarsUp, PlaceOf(ship, uid));
    }

    private void OnJumpStarted(ref FTLStartedEvent args)
    {
        if (IsAwake(args.Entity, out var ship))
            Reflex(ship, Brace, ship.Comp.LocalAABB.Center);
    }

    private void OnJumpCompleted(ref FTLCompletedEvent args)
    {
        if (IsAwake(args.Entity, out var ship))
            Reflex(ship, BreatheOut, ship.Comp.LocalAABB.Center);
    }

    /// <summary>Whether an AI is this ship now.</summary>
    private bool IsAwake(EntityUid uid, out Entity<MapGridComponent> ship)
    {
        ship = default;
        if (!TryComp<WGShipMindComponent>(uid, out var mind) || mind.Being == null || mind.Linked || !TryComp<MapGridComponent>(uid, out var grid))
            return false;

        ship = (uid, grid);
        return true;
    }

    private bool MovesByItself(WGShipBodyComponent body) => body.Reflexes && _cfg.GetCVar(WGShipBodyCVars.Reflexes);

    /// <summary>
    /// Plays a gesture nobody chose. Not in a shushed place or ship, nor when the ship's mind or the server has reflexes off. Returns its number,
    /// or null when it wasn't played.
    /// </summary>
    private int? Reflex(Entity<MapGridComponent> ship, ProtoId<WGShipGesturePrototype> id, Vector2 place, Vector2 side = default, EntityUid? except = null)
    {
        if (!_cfg.GetCVar(WGShipBodyCVars.Enabled)
            || !TryComp<WGShipBodyComponent>(ship, out var body) || !MovesByItself(body)
            || !TryComp<WGShipMindComponent>(ship, out var mind)
            || !_prototype.TryIndex(id, out var gesture)
            || _timing.CurTime < mind.ShushedUntil
            || !IsWhole(gesture) && IsShushed(mind, Tile(ship, place), _timing.CurTime))
            return null;

        var msg = new WGShipGestureEvent { Gesture = id, Place = place, Side = side };
        FindParts(ship, gesture, msg, null, place);
        return Send(ship, mind, gesture, msg, except: except);
    }
}
