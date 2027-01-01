using System.Linq;
using System.Numerics;
using Content.Server.Construction.Components;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Temperature.Components;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared._WG.ShipBody;
using Content.Shared.Atmos;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Light.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.ShipBody;

/// <summary>
/// The crew's hands on the ship. Everybody can knock on a wall, which both sides of it hear. Where somebody is the ship they feel it too: the
/// place and what kind of hand it is, never whose.
/// </summary>
public sealed partial class WGShipBodySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    private static readonly ProtoId<WGShipGesturePrototype> Glow = "WGGestureGlow";
    private static readonly ProtoId<WGShipGesturePrototype> LeanIn = "WGGestureLeanIn";
    private static readonly ProtoId<WGShipGesturePrototype> HighFive = "WGGestureHighFive";
    private static readonly ProtoId<WGShipGesturePrototype> Wince = "WGGestureWince";

    private static readonly VerbCategory TouchCategory = new("wg-ship-touch-category", null);

    private static readonly SoundSpecifier KnockSound = new SoundCollectionSpecifier("MetalThud");

    /// <summary>How far a knock is heard, in tiles, on both sides of the wall.</summary>
    private const float KnockRange = 7f;

    /// <summary>A knock later than this after the last starts a new rhythm, and one has at most this many.</summary>
    private static readonly TimeSpan RhythmGap = TimeSpan.FromSeconds(1.5);
    private const int MostKnocks = 8;

    /// <summary>What one person can do at once, and the seconds each comes back in. A knock costs one, anything else two.</summary>
    private const int HandBudget = 8;
    private const float HandRefill = 0.6f;

    private static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan HighFiveTime = TimeSpan.FromSeconds(1);

    /// <summary>The most parts of a shushed room that clients are told of.</summary>
    private const int MostQuiet = 64;

    /// <summary>What each person who touched something did last.</summary>
    private readonly Dictionary<EntityUid, Hand> _hands = new();

    /// <summary>Who keeps a hand on which ship, where, the gesture that answers it and the number the ship knows the hand by.</summary>
    private readonly Dictionary<EntityUid, (EntityUid Ship, Vector2 Place, int? Answer, int Id)> _holds = new();
    private readonly List<EntityUid> _lettingGo = new();
    private int _holdId;

    private sealed class Hand
    {
        public readonly WGGestureBudget Budget = new();
        public TimeSpan LastKnock = TimeSpan.MinValue;
    }

    private void InitializeTouch()
    {
        SubscribeLocalEvent<GetVerbsEvent<InteractionVerb>>(OnTouchVerbs);
        SubscribeLocalEvent<HandsComponent, WGShipHoldDoAfterEvent>(OnLetGo);
    }

    private void OnTouchVerbs(GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands is not { Count: > 0 } || !CanTouch(args.Target, out var ship))
            return;

        var user = args.User;
        var target = args.Target;
        void Add(WGShipTouch touch, string text, int priority)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString(text),
                Category = TouchCategory,
                Priority = priority,
                Act = () => TryTouch(user, target, touch),
            });
        }

        Add(WGShipTouch.Knock, "wg-ship-touch-knock", 8);
        if (!TryComp<WGShipMindComponent>(ship, out var mind) || mind.Being == null)
            return;

        Add(WGShipTouch.Pat, "wg-ship-touch-pat", 7);
        Add(WGShipTouch.Hold, "wg-ship-touch-hold", 6);
        Add(WGShipTouch.Lean, "wg-ship-touch-lean", 5);
        Add(WGShipTouch.Slap, "wg-ship-touch-slap", 4);
        // Asking for quiet is for those aboard, and only the helm speaks for the whole ship.
        if (Transform(user).GridUid != ship.Owner)
            return;

        var helm = HasComp<ShuttleConsoleComponent>(target);
        var quiet = helm ? _timing.CurTime < mind.ShushedUntil : IsRoomShushed(mind, ShushTile(ship, user), _timing.CurTime);
        if (helm)
            Add(quiet ? WGShipTouch.Speak : WGShipTouch.Shush, quiet ? "wg-ship-touch-speak-ship" : "wg-ship-touch-shush-ship", 3);
        else
            Add(quiet ? WGShipTouch.Speak : WGShipTouch.Shush, quiet ? "wg-ship-touch-speak" : "wg-ship-touch-shush", 3);
    }

    /// <summary>Whether this is a fixed part of a grid that a hand can be laid on: a wall, a door, a lamp, a console or an APC.</summary>
    private bool CanTouch(EntityUid target, out Entity<MapGridComponent> ship)
    {
        ship = default;
        if (!_cfg.GetCVar(WGShipBodyCVars.Touch) || TerminatingOrDeleted(target))
            return false;

        var xform = Transform(target);
        if (!xform.Anchored || xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var comp))
            return false;

        ship = (grid, comp);
        return HasComp<DoorComponent>(target) || HasComp<PoweredLightComponent>(target) || HasComp<ComputerComponent>(target)
               || HasComp<ApcComponent>(target) || IsWall(target);
    }

    /// <summary>Lays a hand on a part of a ship. False when it can't be touched, or the hand has been too busy.</summary>
    public bool TryTouch(EntityUid user, EntityUid target, WGShipTouch touch)
    {
        if (TerminatingOrDeleted(user) || !CanTouch(target, out var ship))
            return false;

        var now = _timing.CurTime;
        if (_hands.Count > 256)
            _hands.Clear();
        if (!_hands.TryGetValue(user, out var hand))
            _hands[user] = hand = new Hand();
        if (!hand.Budget.TryTake(touch == WGShipTouch.Knock ? 1 : 2, HandBudget, HandRefill, now))
        {
            _popup.PopupEntity(Loc.GetString("wg-ship-touch-too-fast"), target, user);
            return false;
        }

        TryComp<WGShipMindComponent>(ship, out var mind);
        if (mind?.Being == null)
            mind = null;

        var place = PlaceOf(ship, target);
        if (touch == WGShipTouch.Knock)
        {
            var first = now > hand.LastKnock + RhythmGap;
            hand.LastKnock = now;
            KnockBothSides(ship, user, target, first);
            if (mind == null)
                return true;

            NoteKnock(mind, place, now);
            if (first && !mind.Linked)
                Reflex(ship, EarsUp, place);
            Feel(ship, mind, user, touch, place, 2f);
            return true;
        }

        if (mind == null)
            return false;

        switch (touch)
        {
            case WGShipTouch.Pat:
                var fiveTo = mind.LastTime + HighFiveTime;
                var five = mind.Last is { } last && _prototype.TryIndex(last, out var made) && made.HighFive
                           && now <= fiveTo + TimeSpan.FromSeconds(made.Length);
                _audio.PlayPvs(KnockSound, target, AudioParams.Default.WithVolume(-9f));
                EndMood(ship.Owner);
                Reflex(ship, five ? HighFive : Glow, place);
                Feel(ship, mind, user, five ? WGShipTouch.HighFive : touch, place, 3f);
                break;
            case WGShipTouch.Slap:
                _audio.PlayPvs(KnockSound, target, AudioParams.Default.WithVolume(1f));
                Reflex(ship, Wince, place);
                Feel(ship, mind, user, touch, place, 2f);
                break;
            case WGShipTouch.Hold:
            case WGShipTouch.Lean:
                return TryHold(ship, mind, user, target, touch, place);
            case WGShipTouch.Shush:
                if (Transform(user).GridUid != ship.Owner)
                    return false;

                Shush(ship, mind, user, target);
                Feel(ship, mind, user, touch, place, 4f);
                break;
            case WGShipTouch.Speak:
                if (Transform(user).GridUid != ship.Owner || !Unshush(ship, mind, user, target))
                    return false;

                Feel(ship, mind, user, touch, place, 3f);
                break;
            default:
                return false;
        }

        return true;
    }

    /// <summary>
    /// Plays a knock on each side of a wall for the people on that side, so the wall swallows it for neither. It tells nobody what is behind
    /// the wall; hearing that stays with the Vox.
    /// </summary>
    private void KnockBothSides(Entity<MapGridComponent> ship, EntityUid user, EntityUid target, bool first)
    {
        var tile = TileOf(ship, target);
        var from = PlaceOf(ship, user);
        var way = _map.GridTileToLocal(ship, ship.Comp, tile).Position - from;
        var step = MathF.Abs(way.X) >= MathF.Abs(way.Y) ? new Vector2i(way.X < 0f ? -1 : 1, 0) : new Vector2i(0, way.Y < 0f ? -1 : 1);

        // A lamp or a console hangs in front of the wall it is knocked on.
        var wall = Blocks(ship, tile) ? tile : tile + step;
        var middle = _transform.ToMapCoordinates(_map.GridTileToLocal(ship, ship.Comp, wall));
        var across = _transform.ToMapCoordinates(_map.GridTileToLocal(ship, ship.Comp, wall + step)).Position - middle.Position;
        var near = Filter.Empty();
        var far = Filter.Empty();
        foreach (var session in Filter.Empty().AddInRange(middle, KnockRange).Recipients)
        {
            if (session.AttachedEntity is not { } listener)
                continue;

            var beyond = Vector2.Dot(_transform.GetWorldPosition(listener) - middle.Position, across) > 0f;
            (beyond ? far : near).AddPlayer(session);
        }

        Knock(ship, near, wall - step, first);
        Knock(ship, far, wall + step, first);
    }

    private void Knock(Entity<MapGridComponent> ship, Filter listeners, Vector2i tile, bool first)
    {
        if (listeners.Count == 0)
            return;

        var at = _map.GridTileToLocal(ship, ship.Comp, tile);
        _audio.PlayStatic(KnockSound, listeners, at, true, AudioParams.Default.WithMaxDistance(KnockRange + 3f).WithVolume(3f));
        if (!first)
            return;

        listeners.RemoveWhereAttachedEntity(HasComp<DeafComponent>);
        _popup.PopupCoordinates(Loc.GetString("wg-ship-touch-knock-heard"), at, listeners, true, PopupType.Medium);
    }

    private bool Blocks(Entity<MapGridComponent> ship, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntities(ship.Owner, ship.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (IsWall(uid.Value) || HasComp<DoorComponent>(uid.Value))
                return true;
        }

        return false;
    }

    /// <summary>Adds a knock to the rhythm the ship's mind can play back.</summary>
    private static void NoteKnock(WGShipMindComponent mind, Vector2 place, TimeSpan now)
    {
        if (mind.Knocks.Count >= MostKnocks || mind.Knocks.Count > 0 && now - mind.Knocks[^1] > RhythmGap)
            mind.Knocks.Clear();

        mind.Knocks.Add(now);
        mind.KnockPlace = place;
    }

    /// <summary>The last rhythm knocked, in seconds from its first knock.</summary>
    private static List<float> Rhythm(WGShipMindComponent mind)
    {
        return mind.Knocks.Select(knock => (float) (knock - mind.Knocks[0]).TotalSeconds).ToList();
    }

    private bool TryHold(Entity<MapGridComponent> ship, WGShipMindComponent mind, EntityUid user, EntityUid target, WGShipTouch touch, Vector2 place)
    {
        var args = new DoAfterArgs(EntityManager, user, HoldTime, new WGShipHoldDoAfterEvent(), user, target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
        };
        if (_holds.ContainsKey(user) || !_doAfter.TryStartDoAfter(args))
            return false;

        var id = ++_holdId;
        _holds[user] = (ship.Owner, place, mind.Linked ? null : Reflex(ship, LeanIn, place), id);
        Feel(ship, mind, user, touch, place, (float) HoldTime.TotalSeconds, id);
        return true;
    }

    private void OnLetGo(Entity<HandsComponent> ent, ref WGShipHoldDoAfterEvent args) => LetGo(ent);

    /// <summary>Lets go for everybody who was deleted or lost their hands, as nothing tells of a hold that ends like that.</summary>
    private void ReleaseGone()
    {
        if (_holds.Count == 0)
            return;

        _lettingGo.Clear();
        foreach (var user in _holds.Keys)
        {
            if (TerminatingOrDeleted(user) || !HasComp<HandsComponent>(user))
                _lettingGo.Add(user);
        }

        foreach (var user in _lettingGo)
        {
            LetGo(user);
        }
    }

    /// <summary>Ends a hold and what answered it. The one who held may no longer exist.</summary>
    private void LetGo(EntityUid user)
    {
        if (!_holds.Remove(user, out var hold) || !TryComp<MapGridComponent>(hold.Ship, out var grid))
            return;

        if (hold.Answer is { } answer)
            RaiseNetworkEvent(new WGShipGestureStopEvent { Id = answer }, _audience.Aboard(hold.Ship));

        if (TryComp<WGShipMindComponent>(hold.Ship, out var mind) && mind.Being != null)
            Feel((hold.Ship, grid), mind, null, WGShipTouch.LetGo, hold.Place, 0f, hold.Id);
    }

    /// <summary>Tells a ship's mind of a hand on it: where, and whether it is small or large, cold or hot. Never whose.</summary>
    private void Feel(Entity<MapGridComponent> ship, WGShipMindComponent mind, EntityUid? user, WGShipTouch touch, Vector2 place, float length, int hold = 0)
    {
        // An AI out in a cyborg has no feeling in its hull.
        if (!TryComp<ActorComponent>(mind.Being, out var actor))
            return;

        RaiseNetworkEvent(new WGShipTouchEvent
        {
            Touch = touch,
            Ship = GetNetEntity(ship),
            Place = place,
            Length = length,
            Hold = hold,
            Words = user is { } hand ? DescribeHand(hand) : string.Empty,
        }, actor.PlayerSession);
    }

    /// <summary>What a hand feels like through a wall.</summary>
    public string DescribeHand(EntityUid user)
    {
        var mass = CompOrNull<PhysicsComponent>(user)?.FixturesMass ?? 70f;
        var heat = CompOrNull<TemperatureComponent>(user)?.CurrentTemperature ?? Atmospherics.T20C;
        return Loc.GetString("wg-ship-touch-hand",
            ("size", mass < 50f ? "small" : mass > 110f ? "large" : "plain"),
            ("heat", heat < 300f ? "cold" : heat > 316f ? "hot" : "warm"));
    }

    /// <summary>The tile whose room somebody aboard shushes: the one they stand on.</summary>
    private Vector2i ShushTile(Entity<MapGridComponent> ship, EntityUid user)
    {
        return TileOf(ship, user);
    }

    /// <summary>Keeps a room quiet for some minutes, or the whole ship when asked at a helm. Warnings still play.</summary>
    private void Shush(Entity<MapGridComponent> ship, WGShipMindComponent mind, EntityUid user, EntityUid target)
    {
        var until = _timing.CurTime + TimeSpan.FromMinutes(_cfg.GetCVar(WGShipBodyCVars.ShushMinutes));
        var whole = HasComp<ShuttleConsoleComponent>(target);
        if (whole)
        {
            mind.ShushedUntil = until;
            EndMood(ship.Owner);
        }
        else
        {
            var tile = ShushTile(ship, user);
            var room = Read(ship, tile, 0, RoomTiles);
            var place = PlaceOf(ship, target);
            var parts = room.Lamps.Concat(room.DarkLamps).Concat(room.Doors).ToList();

            // Asked again, the room stays quiet for longer.
            mind.Shushed.RemoveAll(before => before.Tiles.Contains(tile));
            mind.Shushed.Add(new WGShushedRoom(room.Reached.Keys.ToHashSet(), Nearest(ship, parts, place, MostQuiet), until));
        }

        if (TryComp<WGShipBodyComponent>(ship, out var body))
        {
            if (whole)
                body.Breath = 0f;
            ShowQuiet((ship, body), mind);
        }

        StopShushed(ship, mind);
        _popup.PopupEntity(Loc.GetString(whole ? "wg-ship-touch-shushed-ship" : "wg-ship-touch-shushed"), target, user);
    }

    /// <summary>
    /// Lets a room speak again, or at the helm the ship. A helm lifts only what a helm asked for, and a room only its own. False when there is
    /// nothing to lift.
    /// </summary>
    private bool Unshush(Entity<MapGridComponent> ship, WGShipMindComponent mind, EntityUid user, EntityUid target)
    {
        if (HasComp<ShuttleConsoleComponent>(target))
        {
            if (_timing.CurTime >= mind.ShushedUntil)
                return false;

            mind.ShushedUntil = TimeSpan.Zero;
        }
        else
        {
            var tile = ShushTile(ship, user);
            if (mind.Shushed.RemoveAll(room => room.Tiles.Contains(tile)) == 0)
                return false;
        }

        if (TryComp<WGShipBodyComponent>(ship, out var body))
            ShowQuiet((ship, body), mind);

        _popup.PopupEntity(Loc.GetString("wg-ship-touch-unshushed"), target, user);
        return true;
    }

    /// <summary>Tells clients which lamps and doors are to stay still.</summary>
    private void ShowQuiet(Entity<WGShipBodyComponent> body, WGShipMindComponent mind)
    {
        body.Comp.Quiet = mind.Shushed.SelectMany(room => room.Parts).Distinct().ToList();
        Dirty(body);
    }

    private static bool IsShushed(WGShipMindComponent mind, Vector2i tile, TimeSpan now)
    {
        return now < mind.ShushedUntil || IsRoomShushed(mind, tile, now);
    }

    private static bool IsRoomShushed(WGShipMindComponent mind, Vector2i tile, TimeSpan now)
    {
        return mind.Shushed.Exists(room => now < room.Until && room.Tiles.Contains(tile));
    }
}
