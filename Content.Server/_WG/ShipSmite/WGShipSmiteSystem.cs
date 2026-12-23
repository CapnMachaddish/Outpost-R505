using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Server._NF.Shuttles.Components;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.ShipAdmin;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Popups;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.RMCCore.CameraShake;
using Content.Shared.Administration;
using Content.Shared.Atmos.Components;
using Content.Shared.Buckle.Components;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.Gravity;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Shuttles.Components;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.ShipSmite;

/// <summary>The ship smite: shakes a ship in pulses, each throwing the loose items and people aboard a new way.</summary>
public sealed partial class WGShipSmiteSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private RMCCameraShakeSystem _cameraShake = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private WGShipAdminSystem _ships = default!;

    private const int Pulses = 6;

    /// <summary>The most things one pulse throws on a ship. People come first.</summary>
    private const int MaxPerPulse = 240;

    /// <summary>The most things thrown in one tick, over every ship being shaken.</summary>
    private const int MaxPerTick = 40;

    private const float ThrowDistance = 4f;
    private const float ThrowSpeed = 8f;

    /// <summary>How far ahead the deck has to go on: the throw and the slide after it.</summary>
    private const float DeckNeeded = 6f;

    private const float PathStep = 0.5f;
    private const int CameraShakes = 6;
    private const int CameraStrength = 1;

    private static readonly TimeSpan PulseInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan KnockdownTime = TimeSpan.FromSeconds(2);
    private static readonly SoundSpecifier PulseSound = new SoundCollectionSpecifier("ShuttleImpactSound");
    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Rsi(new ResPath("/Textures/Objects/Consumable/Food/snacks.rsi"), "popcorn");

    private EntityQuery<BuckleComponent> _buckleQuery;
    private EntityQuery<CollisionWakeComponent> _collisionWakeQuery;
    private EntityQuery<GhostComponent> _ghostQuery;
    private EntityQuery<MobStateComponent> _mobQuery;
    private EntityQuery<MovedByPressureComponent> _pressureQuery;
    private EntityQuery<PhysicsComponent> _physicsQuery;
    private EntityQuery<ProjectileComponent> _projectileQuery;
    private EntityQuery<StrapComponent> _strapQuery;

    private readonly HashSet<Entity<PhysicsComponent>> _bodies = new();
    private readonly List<EntityUid> _people = new();

    public override void Initialize()
    {
        base.Initialize();

        _buckleQuery = GetEntityQuery<BuckleComponent>();
        _collisionWakeQuery = GetEntityQuery<CollisionWakeComponent>();
        _ghostQuery = GetEntityQuery<GhostComponent>();
        _mobQuery = GetEntityQuery<MobStateComponent>();
        _pressureQuery = GetEntityQuery<MovedByPressureComponent>();
        _physicsQuery = GetEntityQuery<PhysicsComponent>();
        _projectileQuery = GetEntityQuery<ProjectileComponent>();
        _strapQuery = GetEntityQuery<StrapComponent>();

        // Broadcast, like the stock smites, so it sits with them on anything aboard.
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<FTLStartedEvent>(OnFtlStarted);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var budget = MaxPerTick;
        var query = EntityQueryEnumerator<WGShipSmiteComponent, MapGridComponent>();
        while (query.MoveNext(out var uid, out var smite, out var grid))
        {
            if (now >= smite.NextPulse)
            {
                // A docked ship carried along in another's jump gets no event of its own.
                if (smite.PulsesLeft <= 0 || InJump(uid))
                {
                    RemCompDeferred(uid, smite);
                    continue;
                }

                StartPulse((uid, smite, grid), now);
            }

            while (budget > 0 && smite.Queue.Count > 0)
            {
                var target = smite.Queue[^1];
                smite.Queue.RemoveAt(smite.Queue.Count - 1);
                budget--;
                Throw((uid, grid), target, smite.Direction);
            }
        }
    }

    /// <summary>
    /// Starts shaking a ship. Refuses anything that isn't a ship, a ship in a jump and one already being shaken;
    /// <paramref name="refusal"/> says which.
    /// </summary>
    public bool TryShake(EntityUid grid, [NotNullWhen(false)] out string? refusal)
    {
        refusal = null;
        if (!CanShake(grid))
            refusal = Loc.GetString("wg-ship-smite-refused", ("ship", Name(grid)));
        else if (HasComp<WGShipSmiteComponent>(grid))
            refusal = Loc.GetString("wg-ship-smite-running", ("ship", Name(grid)));
        else if (InJump(grid))
            refusal = Loc.GetString("wg-ship-smite-jumping", ("ship", Name(grid)));

        if (refusal != null)
            return false;

        _ships.WakeTarget(grid);
        var smite = AddComp<WGShipSmiteComponent>(grid);
        smite.PulsesLeft = Pulses;
        smite.NextPulse = _timing.CurTime;
        smite.Direction = _random.NextAngle();
        return true;
    }

    /// <summary>
    /// Whether a grid is a ship: one with an owner, a deed or a vessel design, or an encounter's. A station, outpost
    /// or planet never is, and neither is a grid nothing marks as a ship.
    /// </summary>
    public bool CanShake(EntityUid grid)
    {
        return HasComp<MapGridComponent>(grid)
               && !HasComp<MapComponent>(grid)
               && !_ships.IsPort(grid)
               && (_ships.IsPlayerShip(grid) || HasComp<WGEncounterGridComponent>(grid));
    }

    /// <summary>Whether a ship is in FTL space, by its own jump or docked to a ship that made one.</summary>
    private bool InJump(EntityUid grid)
    {
        return HasComp<FTLMapComponent>(Transform(grid).MapUid);
    }

    private void OnGetVerbs(GetVerbsEvent<Verb> args)
    {
        if (!TryComp<ActorComponent>(args.User, out var actor) ||
            !_admins.HasAdminFlag(actor.PlayerSession, AdminFlags.Fun))
            return;

        var target = HasComp<MapGridComponent>(args.Target) ? args.Target : Transform(args.Target).GridUid;
        if (target is not { } grid)
            return;

        var user = args.User;
        var name = Loc.GetString("wg-ship-smite-name").ToLowerInvariant();
        args.Verbs.Add(new Verb
        {
            Text = name,
            Category = VerbCategory.Smite,
            Icon = VerbIcon,
            Act = () => Smite(user, grid),
            Impact = LogImpact.Extreme,
            Message = string.Join(": ", name, Loc.GetString("wg-ship-smite-description", ("ship", Name(grid)))),
        });
    }

    private void Smite(EntityUid user, EntityUid grid)
    {
        if (!TryShake(grid, out var refusal))
        {
            _popup.PopupCursor(refusal, user, PopupType.MediumCaution);
            return;
        }

        // The verb's own entry names what was clicked, which is often a person and not the ship.
        _adminLog.Add(LogType.Verb, LogImpact.Medium, $"{ToPrettyString(user):user} shook the ship {ToPrettyString(grid):grid} with a smite");
    }

    /// <summary>A jump ends the smite; the jump knocks people about by itself.</summary>
    private void OnFtlStarted(ref FTLStartedEvent args)
    {
        RemComp<WGShipSmiteComponent>(args.Entity);
    }

    /// <summary>Turns the throw well away from the last one, shakes the crew's cameras and lists what to throw.</summary>
    private void StartPulse(Entity<WGShipSmiteComponent, MapGridComponent> ship, TimeSpan now)
    {
        var smite = ship.Comp1;
        smite.PulsesLeft--;
        smite.NextPulse = now + PulseInterval;
        smite.Direction += Angle.FromDegrees(_random.NextFloat(120f, 240f));

        var crew = Filter.BroadcastGrid(ship).RemoveWhereAttachedEntity(uid => _ghostQuery.HasComp(uid));
        _cameraShake.ShakeCamera(crew, CameraShakes, CameraStrength);
        _audio.PlayGlobal(PulseSound, crew, true);

        // Only the ship's own movable bodies: static ones and whatever is in a container are in other trees or none. An item
        // at rest stops colliding, which puts it with the sundries.
        _bodies.Clear();
        _people.Clear();
        smite.Queue.Clear();
        _lookup.GetLocalEntitiesIntersecting(ship.Owner, ship.Comp2.LocalAABB, _bodies, LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Approximate);
        foreach (var body in _bodies)
        {
            if (!IsLoose(body, body.Comp, ship))
                continue;

            if (_mobQuery.HasComp(body))
                _people.Add(body);
            else
                smite.Queue.Add(body);
        }

        // Shuffled, so a ship over the cap doesn't have the same things thrown every time.
        _random.Shuffle(smite.Queue);
        smite.Queue.AddRange(_people);
        if (smite.Queue.Count > MaxPerPulse)
            smite.Queue.RemoveRange(0, smite.Queue.Count - MaxPerPulse);

        _bodies.Clear();
        _people.Clear();
    }

    /// <summary>
    /// Whether something lies or stands free on this deck. Not if it is held, buckled, a seat or bed with someone buckled
    /// in, anchored, weightless, a ghost, a shot in flight or in magboots.
    /// </summary>
    private bool IsLoose(EntityUid uid, PhysicsComponent body, EntityUid grid)
    {
        var xform = Transform(uid);
        return xform.ParentUid == grid
               && !xform.Anchored
               && (body.BodyType & (BodyType.Dynamic | BodyType.KinematicController)) != 0
               && (body.CanCollide || _collisionWakeQuery.HasComp(uid)) // an item at rest, not something burrowed or phased out
               && !_ghostQuery.HasComp(uid)
               && !_projectileQuery.HasComp(uid)
               && !_gravity.IsWeightless(uid) // nothing would slow it down, so it could drift out by any opening
               && !(_buckleQuery.TryComp(uid, out var buckle) && buckle.Buckled)
               && !(_strapQuery.TryComp(uid, out var strap) && strap.BuckledEntities.Count > 0)
               && !(_pressureQuery.TryComp(uid, out var pressure) && !pressure.Enabled);
    }

    /// <summary>Throws one thing along the pulse, or back the other way if it would leave the ship, or not at all.</summary>
    private void Throw(Entity<MapGridComponent> ship, EntityUid uid, Angle direction)
    {
        // It may have been picked up, buckled in or deleted since the pulse began.
        if (TerminatingOrDeleted(uid) || !_physicsQuery.TryComp(uid, out var body) || !IsLoose(uid, body, ship))
            return;

        var from = Transform(uid).LocalPosition;
        var way = direction.ToVec();
        if (!StaysAboard(ship, from, way))
        {
            way = -way;
            if (!StaysAboard(ship, from, way))
                return;
        }

        if (_mobQuery.HasComp(uid) && !HasComp<FTLKnockdownImmuneComponent>(uid))
            _stun.TryKnockdown(uid, KnockdownTime, true);

        // From a standstill, so pulses never add up to a speed that goes through walls.
        _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
        _physics.SetAngularVelocity(uid, 0f, body: body);
        var throwVector = _transform.GetWorldRotation(ship.Owner).RotateVec(way) * ThrowDistance;
        _throwing.TryThrow(uid, throwVector, ThrowSpeed, compensateFriction: true, playSound: false);
    }

    /// <summary>
    /// Whether the way ahead has deck under it as far as needed, or a wall or window filling a whole tile before it ends.
    /// A door only counts welded shut, since someone thrown at one can open it. Windows and rails along one side of a tile
    /// never do.
    /// </summary>
    private bool StaysAboard(Entity<MapGridComponent> ship, Vector2 from, Vector2 way)
    {
        var last = (from / ship.Comp.TileSize).Floored();
        for (var distance = PathStep; distance <= DeckNeeded; distance += PathStep)
        {
            var tile = ((from + way * distance) / ship.Comp.TileSize).Floored();
            if (tile == last)
                continue;

            last = tile;
            if (!_maps.TryGetTile(ship.Comp, tile, out var deck) || deck.IsEmpty)
                return false;

            foreach (var anchored in _maps.GetAnchoredEntities(ship, tile))
            {
                if (_physicsQuery.TryComp(anchored, out var body)
                    && body.CanCollide
                    && body.Hard
                    && (body.CollisionLayer & (int) CollisionGroup.Impassable) != 0
                    && _shuttle.WgFillsTile(anchored))
                    return true;
            }
        }

        return true;
    }
}
