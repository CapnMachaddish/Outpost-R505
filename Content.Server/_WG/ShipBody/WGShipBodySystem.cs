using System.Numerics;
using Content.Server._WG.Planets;
using Content.Server.Administration.Logs;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.HelmLink;
using Content.Shared._WG.ShipBody;
using Content.Shared.Database;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Content.Shared.Tag;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.ShipBody;

/// <summary>
/// Lets whoever is a ship speak with its lamps, doors and hull. The server decides whether a gesture happens and which parts take it, and
/// sends one message; it never touches a lamp or a door. This file makes gestures, .Rooms finds the parts, .Reflexes is what the ship does
/// by itself, and .Touch is the crew's hands on it.
/// </summary>
public sealed partial class WGShipBodySystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private SharedStealthSystem _stealth = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StationAiVisionSystem _vision = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGGridAudienceSystem _audience = default!;

    /// <summary>Warnings a ship can give in a minute, so that a false alarm is no siren.</summary>
    public const int WarningsPerMinute = 2;

    /// <summary>Gestures at one person in a minute, and how long they are left alone after that many.</summary>
    public const int AtOnePerson = 3;
    public static readonly TimeSpan LeftAlone = TimeSpan.FromMinutes(5);

    /// <summary>The same gesture this soon after itself counts as a repeat; the third in a row comes out small.</summary>
    private static readonly TimeSpan RepeatWindow = TimeSpan.FromSeconds(20);
    private const float TiredDepth = 0.5f;

    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    /// <summary>How far from the view the person a gesture starts from can be, in tiles.</summary>
    private const float PersonRange = 8f;

    /// <summary>How far past the hull people are sent what a ship shows other ships, in tiles.</summary>
    private const float SeenFrom = 30f;

    /// <summary>How far from its place a gesture is sent, in tiles, when it is about a person or takes less than the whole ship.</summary>
    private const float SentTo = 30f;

    /// <summary>How much longer than by the score a gesture may play on a client, which can be behind or play it as a slow fade.</summary>
    private static readonly TimeSpan Behind = TimeSpan.FromSeconds(4);

    /// <summary>The number of the last performance.</summary>
    private int _id;

    /// <summary>Raised with every gesture sent. Tests read it.</summary>
    public event Action<WGShipGestureEvent, Filter>? Sent;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGShipGestureRequest>(OnRequest);
        SubscribeNetworkEvent<WGShipBodySetRequest>(OnSet);
        InitializeReflexes();
        InitializeTouch();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _hands.Clear();
        _holds.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateReflexes();
    }

    private void OnRequest(WGShipGestureRequest msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } being)
            return;

        EntityUid? target = null;
        if (msg.Target is { } net && TryGetEntity(net, out var found))
            target = found;

        if (FailureText(TryGesture(being, msg.Gesture, target)) is { } text)
            _popup.PopupCursor(Loc.GetString(text), args.SenderSession);
    }

    private void OnSet(WGShipBodySetRequest msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } being || !TryGetBody(being, out var ship, out _, out var linked) || linked)
            return;

        var (body, mind) = Wake(ship);
        if (msg.Reflexes is { } reflexes)
        {
            body.Comp.Reflexes = reflexes;
            Dirty(body);
        }
        else
        {
            EndMood((body.Owner, body.Comp));
        }

        mind.LastActive = _timing.CurTime;
    }

    private static string? FailureText(WGGestureResult result)
    {
        return result switch
        {
            WGGestureResult.Disabled => "wg-ship-gesture-fail-disabled",
            WGGestureResult.OnlyAi => "wg-ship-gesture-fail-only-ai",
            WGGestureResult.Elsewhere => "wg-ship-gesture-fail-elsewhere",
            WGGestureResult.NoTarget => "wg-ship-gesture-fail-no-target",
            WGGestureResult.NoPerson => "wg-ship-gesture-fail-no-person",
            WGGestureResult.Unseen => "wg-ship-gesture-fail-unseen",
            WGGestureResult.TooSoon => "wg-ship-gesture-fail-too-soon",
            WGGestureResult.Shushed => "wg-ship-gesture-fail-shushed",
            WGGestureResult.LeaveThemBe => "wg-ship-gesture-fail-leave-them-be",
            WGGestureResult.NoKnock => "wg-ship-gesture-fail-no-knock",
            WGGestureResult.NotDocked => "wg-ship-gesture-fail-not-docked",
            _ => null,
        };
    }

    /// <summary>
    /// The ship somebody is right now, and what they look through: an AI in a powered core that is bolted down, or a body plugged into a
    /// helm. An AI out in a cyborg isn't the ship.
    /// </summary>
    public bool TryGetBody(EntityUid being, out Entity<MapGridComponent> ship, out EntityUid view, out bool linked)
    {
        ship = default;
        view = default;
        linked = false;
        if (TryComp<WGHelmLinkComponent>(being, out var link))
        {
            linked = true;
            view = link.Eye;
        }
        else if (HasComp<StationAiHeldComponent>(being)
                 && _stationAi.WGBodyOf(being) == being
                 && _stationAi.TryGetCore(being, out var core)
                 && Transform(core.Owner).Anchored
                 && core.Comp?.RemoteEntity is { } eye)
        {
            view = eye;
        }
        else
        {
            return false;
        }

        if (TerminatingOrDeleted(view) || Transform(being).GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var comp))
            return false;

        ship = (grid, comp);
        return true;
    }

    /// <summary>
    /// Makes a gesture for whoever is a ship, where they look. It is refused on another ship, at something no camera shows, in a shushed
    /// room, and past the limits.
    /// </summary>
    public WGGestureResult TryGesture(EntityUid being, ProtoId<WGShipGesturePrototype> id, EntityUid? target = null)
    {
        if (!_prototype.TryIndex(id, out var gesture) || !gesture.Chosen)
            return WGGestureResult.Unknown;

        if (!_cfg.GetCVar(WGShipBodyCVars.Enabled))
            return WGGestureResult.Disabled;

        if (!TryGetBody(being, out var ship, out var view, out var linked))
            return WGGestureResult.NoBody;

        if (linked && !gesture.Linked)
            return WGGestureResult.OnlyAi;

        var viewXform = Transform(view);
        if (viewXform.GridUid != ship.Owner)
            return WGGestureResult.Elsewhere;

        if (target == being || target == view || gesture.Target == WGGestureTarget.None)
            target = null;

        // A pick that needs nothing is about nothing when what is under the mouse won't do.
        var refusal = CheckTarget(ship, gesture, target);
        if (refusal != WGGestureResult.Done && gesture.Target != WGGestureTarget.Maybe)
            return refusal;
        if (refusal != WGGestureResult.Done)
            target = null;

        var (body, mind) = Wake(ship);
        var looks = PlaceOf(ship, view);
        var place = looks;
        if (gesture.KnockBack)
        {
            if (mind.Knocks.Count == 0)
                return WGGestureResult.NoKnock;

            place = mind.KnockPlace;
        }

        var person = gesture.Target == WGGestureTarget.Person ? target
            : gesture.Route != WGGestureRoute.None ? NearestPerson(ship, view)
            : null;
        if (gesture.Route == WGGestureRoute.ToView && person == null)
            return WGGestureResult.NoPerson;

        // What it is about is where it happens; a way starts at its person, or at the view when nobody is there.
        if (target is { } about && gesture.Route == WGGestureRoute.None)
            place = PlaceOf(ship, about);
        else if (person is { } start)
            place = PlaceOf(ship, start);

        var now = _timing.CurTime;
        if (!gesture.Warning && IsShushed(mind, Tile(ship, place), now))
            return WGGestureResult.Shushed;

        // A way can lead into a shushed room from outside it.
        if (!gesture.Warning && target is { } end && IsShushed(mind, TileOf(ship, end), now))
            return WGGestureResult.Shushed;

        var msg = new WGShipGestureEvent { Gesture = gesture.ID, Place = place };
        FindParts(ship, gesture, msg, target, looks);
        if (gesture.ID == DockKiss.Id && msg.Doors is not { Count: > 0 })
            return WGGestureResult.NotDocked;

        if (!MayNow(mind, gesture, now))
            return WGGestureResult.TooSoon;

        var singled = gesture.Target == WGGestureTarget.Person ? person : null;
        if (singled is { } alone && mind.SingledOut.TryGetValue(alone, out var times) && now < times.ImmuneUntil)
            return WGGestureResult.LeaveThemBe;

        if (!mind.Budget.TryTake(gesture.Cost, _cfg.GetCVar(WGShipBodyCVars.Budget), _cfg.GetCVar(WGShipBodyCVars.Refill), now))
            return WGGestureResult.TooSoon;

        if (singled is { } one)
            NoteSingledOut(mind, one, now);

        mind.Next[gesture.ID] = now + TimeSpan.FromSeconds(gesture.Cooldown);
        mind.InARow = mind.Last?.Id == gesture.ID && now - mind.LastTime < RepeatWindow ? mind.InARow + 1 : 1;
        mind.Last = gesture.ID;
        mind.LastTime = mind.LastActive = now;
        if (gesture.Warning)
            mind.Warnings.Add(now);

        msg.Depth = mind.InARow >= 3 && !gesture.Mood ? TiredDepth : 1f;
        msg.Target = GetNetEntity(target);
        msg.Person = GetNetEntity(person);
        if (gesture.KnockBack)
            msg.Beats = Rhythm(mind);

        if (gesture.Mood)
            SetMood(body, mind, gesture, place, now);
        else
            Send(ship, mind, gesture, msg, target, person);

        var subject = target is { } logged ? ToPrettyString(logged).ToString() : "nothing";
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(being):player} made {ToPrettyString(ship.Owner):grid} do {gesture.ID}, about {subject}");
        return WGGestureResult.Done;
    }

    /// <summary>Whether a gesture can be about this: aboard, of the right kind, and shown by a camera.</summary>
    private WGGestureResult CheckTarget(Entity<MapGridComponent> ship, WGShipGesturePrototype gesture, EntityUid? target)
    {
        if (gesture.Target == WGGestureTarget.None)
            return WGGestureResult.Done;

        if (target is not { } about || TerminatingOrDeleted(about))
            return gesture.Target == WGGestureTarget.Person ? WGGestureResult.NoPerson : WGGestureResult.NoTarget;

        if (Transform(about).GridUid != ship.Owner)
            return WGGestureResult.Elsewhere;

        var isPerson = HasComp<MobStateComponent>(about);
        if (gesture.Target == WGGestureTarget.Person && !isPerson)
            return WGGestureResult.NoPerson;

        if (gesture.Target == WGGestureTarget.Thing && isPerson)
            return WGGestureResult.NoTarget;

        return Sees(ship, about) ? WGGestureResult.Done : WGGestureResult.Unseen;
    }

    /// <summary>Whether a gesture's own wait is over and there is room for another warning.</summary>
    private static bool MayNow(WGShipMindComponent mind, WGShipGesturePrototype gesture, TimeSpan now)
    {
        if (mind.Next.TryGetValue(gesture.ID, out var next) && now < next)
            return false;

        mind.Warnings.RemoveAll(time => now - time > Minute);
        return !gesture.Warning || mind.Warnings.Count < WarningsPerMinute;
    }

    /// <summary>Counts a gesture at one person. After a few in a minute they are left alone for a while.</summary>
    private static void NoteSingledOut(WGShipMindComponent mind, EntityUid person, TimeSpan now)
    {
        if (!mind.SingledOut.TryGetValue(person, out var singled))
            mind.SingledOut[person] = singled = new WGSingledOut();

        singled.Times.RemoveAll(time => now - time > Minute);
        singled.Times.Add(now);
        if (singled.Times.Count >= AtOnePerson)
        {
            singled.ImmuneUntil = now + LeftAlone;
            singled.Times.Clear();
        }
    }

    /// <summary>Whether a camera shows this and it isn't shut in something or cloaked.</summary>
    private bool Sees(Entity<MapGridComponent> ship, EntityUid about)
    {
        return !_containers.IsEntityInContainer(about)
               && !(TryComp<StealthComponent>(about, out var stealth) && stealth.Enabled
                    && _stealth.GetVisibility(about, stealth) < stealth.ExamineThreshold)
               && Sees(ship, PlaceOf(ship, about));
    }

    /// <summary>Whether a camera shows a place aboard.</summary>
    private bool Sees(Entity<MapGridComponent> ship, Vector2 place)
    {
        return TryComp<BroadphaseComponent>(ship, out var broadphase)
               && _vision.IsAccessible((ship.Owner, broadphase, ship.Comp), Tile(ship, place));
    }

    /// <summary>The living person nearest to where a ship's mind looks, of those a camera shows.</summary>
    private EntityUid? NearestPerson(Entity<MapGridComponent> ship, EntityUid view)
    {
        EntityUid? best = null;
        var nearest = float.MaxValue;
        var from = PlaceOf(ship, view);
        foreach (var person in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(view).Coordinates, PersonRange))
        {
            if (Transform(person).GridUid != ship.Owner || _mobState.IsDead(person))
                continue;

            var distance = (PlaceOf(ship, person) - from).LengthSquared();
            if (distance >= nearest || !Sees(ship, person))
                continue;

            nearest = distance;
            best = person.Owner;
        }

        return best;
    }

    /// <summary>The components of a ship somebody is, made when it has none yet.</summary>
    private (Entity<WGShipBodyComponent> Body, WGShipMindComponent Mind) Wake(EntityUid ship)
    {
        var body = EnsureComp<WGShipBodyComponent>(ship);
        if (!body.Awake)
        {
            body.Awake = true;
            Dirty(ship, body);
        }

        return ((ship, body), EnsureComp<WGShipMindComponent>(ship));
    }

    private void SetMood(Entity<WGShipBodyComponent> body, WGShipMindComponent mind, WGShipGesturePrototype gesture, Vector2 place, TimeSpan now)
    {
        body.Comp.Mood = gesture.ID;
        body.Comp.MoodStart = now;
        body.Comp.MoodPlace = place;
        mind.MoodEnd = now + TimeSpan.FromSeconds(gesture.Length);
        Dirty(body);
    }

    /// <summary>Lets a ship's lamps come back from its mood. False if it was in none.</summary>
    public bool EndMood(Entity<WGShipBodyComponent?> ship)
    {
        if (!Resolve(ship, ref ship.Comp, false) || ship.Comp.Mood == null)
            return false;

        ship.Comp.Mood = null;
        Dirty(ship, ship.Comp);
        return true;
    }

    /// <summary>
    /// Sends a gesture to those aboard, and to those near the hull if it is meant for them. One about a person, or of less than the whole
    /// ship, goes only to those near it and the ship's mind, as it says where that person or fire is. <paramref name="except"/> is left
    /// out: the ship's mind, where the gesture would tell it something it can't see.
    /// </summary>
    private int Send(Entity<MapGridComponent> ship, WGShipMindComponent mind, WGShipGesturePrototype gesture, WGShipGestureEvent msg,
        EntityUid? target = null, EntityUid? person = null, EntityUid? except = null)
    {
        msg.Id = ++_id;
        msg.Ship = GetNetEntity(ship);
        var filter = Audience(ship, gesture.Outside);
        if (person != null || gesture.Reach != WGGestureReach.Ship)
        {
            var middle = _transform.ToMapCoordinates(new EntityCoordinates(ship, msg.Place)).Position;
            filter.RemoveWhereAttachedEntity(uid =>
                uid != mind.Being && (_transform.GetWorldPosition(uid) - middle).LengthSquared() > SentTo * SentTo);
        }

        if (except is { } being && TryComp<ActorComponent>(being, out var actor))
            filter.RemovePlayer(actor.PlayerSession);

        RaiseNetworkEvent(msg, filter);
        Sent?.Invoke(msg, filter);

        var now = _timing.CurTime;
        mind.Playing.RemoveAll(running => now >= running.Until);
        mind.Playing.Add(new WGRunningGesture(msg.Id, gesture.Warning, gesture.Outside, IsWhole(gesture) ? null : msg.Place, target, person,
            now + TimeSpan.FromSeconds(gesture.Length + WGGestureScore.LongestWait(gesture, msg, ship.Comp.LocalAABB)) + Behind));
        return msg.Id;
    }

    /// <summary>Whether a gesture belongs to the hull and to no place in it, so that one shushed room only keeps its own lamps out of it.</summary>
    private static bool IsWhole(WGShipGesturePrototype gesture)
    {
        return gesture.Reach == WGGestureReach.Ship && !gesture.Tracks.Exists(track => track.Radius > 0f);
    }

    private Filter Audience(Entity<MapGridComponent> ship, bool outside)
    {
        var filter = _audience.Aboard(ship);
        if (!outside)
            return filter;

        var middle = _transform.ToMapCoordinates(new EntityCoordinates(ship, ship.Comp.LocalAABB.Center));
        return filter.AddInRange(middle, ship.Comp.LocalAABB.Size.Length() / 2f + SeenFrom);
    }

    /// <summary>Ends every gesture but warnings that plays, or is about something, in a shushed place.</summary>
    private void StopShushed(Entity<MapGridComponent> ship, WGShipMindComponent mind)
    {
        var now = _timing.CurTime;
        mind.Playing.RemoveAll(running => now >= running.Until);
        for (var i = mind.Playing.Count - 1; i >= 0; i--)
        {
            var running = mind.Playing[i];
            if (running.Warning
                || now >= mind.ShushedUntil && !(running.Place is { } place && IsShushed(mind, Tile(ship, place), now)) && !IsShushedAt(running.Target) && !IsShushedAt(running.Person))
                continue;

            mind.Playing.RemoveAt(i);
            RaiseNetworkEvent(new WGShipGestureStopEvent { Id = running.Id }, Audience(ship, running.Outside));
        }

        bool IsShushedAt(EntityUid? about)
        {
            return about is { } uid && !TerminatingOrDeleted(uid) && Transform(uid).GridUid == ship.Owner
                   && IsShushed(mind, TileOf(ship, uid), now);
        }
    }
}
