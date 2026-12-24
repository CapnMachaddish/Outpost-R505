using System.Numerics;
using Content.Server._WG.Numob;
using Content.Server.Administration.Logs;
using Content.Server.Hands.Systems;
using Content.Server.Storage.Components;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.Perch;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Alert;
using Content.Shared.Buckle.Components;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Storage.Components;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Content.Shared.Wall;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Map.Events;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.Perch;

/// <summary>Sits a body on something, keeps it there and takes it off again. Races bring their own way up.</summary>
public sealed partial class WGPerchSystem : SharedWGPerchSystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private FixtureSystem _fixtures = default!;
    [Dependency] private MobHazardSystem _hazards = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    /// <summary>How long it takes to shake someone off.</summary>
    public static readonly TimeSpan ShakeTime = TimeSpan.FromSeconds(2);

    /// <summary>How far a sitter and its perch can come apart before it is off, in tiles.</summary>
    private const float Slack = 0.4f;

    /// <summary>How far past the middle of a drawn sitter an aimed shot still hits, in tiles.</summary>
    private const float AimMargin = 0.25f;

    /// <summary>The furthest from its perch a sitter lands, in tiles. A tile away diagonally is the most it needs.</summary>
    private const float LandingReach = 1.8f;

    private static readonly ProtoId<AlertPrototype> Alert = "WGPerched";
    private static readonly ProtoId<AlertPrototype> ArmedAlert = "WGPerchedArmed";
    private static readonly SoundSpecifier FallSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg");

    private static readonly SpriteSpecifier DownIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/arrow-down.svg.192dpi.png"));

    private static readonly Vector2i[] Around = [new(0, -1), new(1, 0), new(-1, 0), new(0, 1)];

    private readonly List<EntityUid> _saved = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPerchedComponent, WGPerchHopDownAlertEvent>(OnAlert);
        SubscribeLocalEvent<WGPerchedComponent, MoveInputEvent>(OnMoveInput);
        SubscribeLocalEvent<WGPerchedComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGPerchedComponent, StunnedEvent>(OnStunned);
        SubscribeLocalEvent<WGPerchedComponent, KnockedDownEvent>(OnKnockedDown);
        // Off the perch first, where throws are blocked, so that a disarm still gets the item out of their hand.
        SubscribeLocalEvent<WGPerchedComponent, DisarmedEvent>(OnShoved, before: [typeof(HandsSystem)]);
        SubscribeLocalEvent<WGPerchedComponent, WolfmedBodyHitEvent>(OnHit);
        SubscribeLocalEvent<WGPerchedComponent, PullStartedMessage>(OnPulled);

        SubscribeLocalEvent<WGPerchTakenComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGPerchTakenComponent, WGPerchShakeDoAfterEvent>(OnShaken);
        SubscribeLocalEvent<WGPerchTakenComponent, StorageAfterOpenEvent>(OnOpened);
        SubscribeLocalEvent<WGPerchTakenComponent, ComponentShutdown>(OnTakenShutdown);

        SubscribeLocalEvent<BeforeSerializationEvent>(OnBeforeSave);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        // Paused ones too: a body someone was changed out of is set aside, and leaves its perch behind.
        var query = AllEntityQuery<WGPerchedComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var perched, out var xform))
        {
            if (!IsLoose(uid, xform) || TerminatingOrDeleted(perched.Spot) || _containers.IsEntityInContainer(perched.Spot)
                || !_transform.InRange(xform.Coordinates, Transform(perched.Spot).Coordinates, Slack))
                Leave(uid, WGPerchEnd.Gone);
        }
    }

    #region Sitting down

    /// <summary>
    /// Whether something is tall furniture to sit on. What hangs on a wall isn't, whatever it is made after, and neither is
    /// anything that blocks the view: a sitter would see past it.
    /// </summary>
    public bool IsFurniture(EntityUid uid)
    {
        return CompOrNull<WGPerchSpotComponent>(uid)?.Raise > 0f && !HasComp<WallMountComponent>(uid) && !HasComp<OccluderComponent>(uid);
    }

    /// <summary>
    /// Why someone can't sit there, as the name of a string, or null if they can. What it takes to get up there is not checked.
    /// </summary>
    public string? WhyNot(EntityUid sitter, EntityUid spot)
    {
        if (!HasComp<WGPercherComponent>(sitter) || HasComp<WGPerchedComponent>(sitter) || !IsLoose(sitter, Transform(sitter))
            || TryComp<BuckleComponent>(sitter, out var buckle) && buckle.Buckled
            || TryComp<PullableComponent>(sitter, out var pullable) && pullable.BeingPulled)
            return "wg-perch-refuse-busy";

        if (HasComp<WGPerchTakenComponent>(spot))
            return "wg-perch-refuse-taken";

        if (TryComp<EntityStorageComponent>(spot, out var storage) && storage.Open)
            return "wg-perch-refuse-open";

        return TerminatingOrDeleted(spot) || HasComp<WGPerchedComponent>(spot) || _containers.IsEntityInContainer(spot)
            ? "wg-perch-refuse-busy"
            : null;
    }

    /// <summary>
    /// Sits someone on something at once. Furniture says how high; pass <paramref name="raise"/> for anything else, such as
    /// a lap. They land where they came <paramref name="from"/> if they can.
    /// </summary>
    public bool TrySit(EntityUid sitter, EntityUid spot, EntityCoordinates? from = null, float? raise = null)
    {
        var furniture = IsFurniture(spot);
        if (furniture)
            raise ??= Comp<WGPerchSpotComponent>(spot).Raise;

        if (raise is not { } height || WhyNot(sitter, spot) != null)
            return false;

        _transform.SetCoordinates(sitter, _transform.GetMoverCoordinates(spot));
        Physics.SetLinearVelocity(sitter, Vector2.Zero);

        var perched = EnsureComp<WGPerchedComponent>(sitter);
        perched.Spot = spot;
        perched.Raise = height;
        perched.From = from;
        perched.FromSafe = from is { } start && IsSafeAt(start);
        Dirty(sitter, perched);

        var taken = EnsureComp<WGPerchTakenComponent>(spot);
        taken.Sitter = sitter;
        if (furniture)
            OpenToShots(sitter, (spot, taken), height);
        Dirty(spot, taken);

        _alerts.ShowAlert(sitter, AlertFor(sitter));
        return true;
    }

    /// <summary>The alert that says what this sitter can't do up there.</summary>
    private ProtoId<AlertPrototype> AlertFor(EntityUid sitter)
    {
        return CompOrNull<WGPercherComponent>(sitter)?.Guns == WGPerchGuns.OneHanded ? ArmedAlert : Alert;
    }

    /// <summary>The sitter is above the furniture, so it doesn't shield them, and a shot at where they are drawn hits.</summary>
    private void OpenToShots(EntityUid sitter, Entity<WGPerchTakenComponent> spot, float raise)
    {
        if (!HasComp<RequireProjectileTargetComponent>(spot))
        {
            AddComp<RequireProjectileTargetComponent>(spot);
            spot.Comp.LetsShotsPast = true;
        }

        _fixtures.TryCreateFixture(sitter, new PhysShapeCircle(raise + AimMargin), AimFixture, density: 0f,
            collisionLayer: (int) CollisionGroup.BulletImpassable);
    }

    /// <summary>Whether a body is on the floor by itself: not carried, seated or inside something.</summary>
    private bool IsLoose(EntityUid uid, TransformComponent xform)
    {
        return (xform.ParentUid == xform.GridUid || xform.ParentUid == xform.MapUid) && !_containers.IsEntityInContainer(uid);
    }

    #endregion

    #region Getting off

    /// <summary>Takes someone off their perch and lands them beside it. False if they were on none.</summary>
    public bool Leave(EntityUid sitter, WGPerchEnd end = WGPerchEnd.HoppedDown)
    {
        if (!TryComp<WGPerchedComponent>(sitter, out var perched) || perched.LifeStage > ComponentLifeStage.Running)
            return false;

        var spot = perched.Spot;
        var from = perched.From;
        // A floor that has become a hazard since is no way down.
        if (perched.FromSafe && from is { } start && !IsSafeAt(start))
            from = null;

        RemComp<WGPerchedComponent>(sitter);
        if (TerminatingOrDeleted(sitter))
            return true;

        if (end != WGPerchEnd.Gone && FindLanding(sitter, spot, from) is { } landing)
            _transform.SetCoordinates(sitter, landing);

        if (end == WGPerchEnd.Tipped)
        {
            _audio.PlayPvs(FallSound, sitter);
            _popup.PopupEntity(Loc.GetString("wg-perch-tipped"), sitter, sitter, PopupType.MediumCaution);
            if (TryComp<WGPercherComponent>(sitter, out var percher) && percher.FallKnockdown > TimeSpan.Zero)
                _stun.TryKnockdown(sitter, percher.FallKnockdown, true);
        }

        var ev = new WGPerchEndedEvent(spot, end);
        RaiseLocalEvent(sitter, ref ev);
        return true;
    }

    /// <inheritdoc/>
    protected override void Leaving(Entity<WGPerchedComponent> ent)
    {
        if (!TerminatingOrDeleted(ent))
        {
            _alerts.ClearAlert(ent, Alert);
            _alerts.ClearAlert(ent, ArmedAlert);
            _fixtures.DestroyFixture(ent, AimFixture);
        }

        if (!TerminatingOrDeleted(ent.Comp.Spot) && TryComp<WGPerchTakenComponent>(ent.Comp.Spot, out var taken)
            && taken.Sitter == ent.Owner)
            RemComp<WGPerchTakenComponent>(ent.Comp.Spot);
    }

    private void OnTakenShutdown(Entity<WGPerchTakenComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.LetsShotsPast && !TerminatingOrDeleted(ent))
            RemComp<RequireProjectileTargetComponent>(ent);

        // Destroyed under them. When they left by themselves, they are off already.
        if (!TerminatingOrDeleted(ent.Comp.Sitter) && TryComp<WGPerchedComponent>(ent.Comp.Sitter, out var perched)
            && perched.Spot == ent.Owner)
            Leave(ent.Comp.Sitter);
    }

    /// <summary>
    /// Where someone comes down: where they came up from, so a perch is no way past what it stands in, or else a free
    /// tile beside it. Null if there is none, and then they are left to be pushed off it.
    /// </summary>
    private EntityCoordinates? FindLanding(EntityUid sitter, EntityUid spot, EntityCoordinates? from)
    {
        if (from is { } start && CanLand(sitter, spot, start))
            return start;

        var middle = _transform.GetMoverCoordinates(sitter);
        if (_transform.GetGrid(middle) is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return null;

        var tile = Maps.TileIndicesFor(gridUid, grid, middle);
        foreach (var way in Around)
        {
            var beside = Maps.GridTileToLocal(gridUid, grid, tile + way);
            if (CanLand(sitter, spot, beside) && Maps.TryGetTileRef(gridUid, grid, tile + way, out var floor) && IsSafeFloor(floor))
                return beside;
        }

        return null;
    }

    /// <summary>
    /// Whether a tile holds what comes down on it: no lava, chasm, mine or water, and no edge or stairs down to the
    /// level below.
    /// </summary>
    public bool IsSafeFloor(TileRef tile)
    {
        if (tile.Tile.IsEmpty || _turf.GetContentTileDefinition(tile).WGLiquidDepth > 0f || !TryComp<MapGridComponent>(tile.GridUid, out var grid))
            return false;

        var anchored = Maps.GetAnchoredEntities(tile.GridUid, grid, tile.GridIndices);
        while (anchored.MoveNext(out var uid))
        {
            if (_hazards.IsHazardEntity(uid.Value) || HasComp<CEZLevelHighGroundComponent>(uid))
                return false;
        }

        return true;
    }

    private bool IsSafeAt(EntityCoordinates where)
    {
        return where.IsValid(EntityManager) && _turf.TryGetTileRef(where, out var tile) && IsSafeFloor(tile.Value);
    }

    private bool CanLand(EntityUid sitter, EntityUid spot, EntityCoordinates where)
    {
        return where.IsValid(EntityManager)
               && _transform.InRange(Transform(sitter).Coordinates, where, LandingReach)
               && _turf.TryGetTileRef(where, out var tile) && !tile.Value.Tile.IsEmpty
               && !_turf.IsTileBlocked(tile.Value, CollisionGroup.MobMask)
               && _interaction.InRangeUnobstructed(sitter, where, LandingReach, predicate: uid => uid == spot);
    }

    private void OnAlert(Entity<WGPerchedComponent> ent, ref WGPerchHopDownAlertEvent args)
    {
        if (!args.Handled)
            args.Handled = Blocker.CanConsciouslyPerformAction(ent) && Leave(ent);
    }

    private void OnMoveInput(Entity<WGPerchedComponent> ent, ref MoveInputEvent args)
    {
        if (args.HasDirectionalMovement && Blocker.CanConsciouslyPerformAction(ent))
            Leave(ent);
    }

    private void OnMobState(Entity<WGPerchedComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            Leave(ent, WGPerchEnd.Tipped);
    }

    /// <summary>Not raised by falling asleep, so a sleeper stays up there.</summary>
    private void OnStunned(Entity<WGPerchedComponent> ent, ref StunnedEvent args)
    {
        Leave(ent, WGPerchEnd.Tipped);
    }

    private void OnKnockedDown(Entity<WGPerchedComponent> ent, ref KnockedDownEvent args)
    {
        Leave(ent, WGPerchEnd.Tipped);
    }

    private void OnShoved(Entity<WGPerchedComponent> ent, ref DisarmedEvent args)
    {
        Leave(ent, WGPerchEnd.Tipped);
    }

    private void OnHit(Entity<WGPerchedComponent> ent, ref WolfmedBodyHitEvent args)
    {
        if (CompOrNull<WGPercherComponent>(ent)?.HitToFall is { } least && args.Damage >= least)
            Leave(ent, WGPerchEnd.Tipped);
    }

    private void OnPulled(Entity<WGPerchedComponent> ent, ref PullStartedMessage args)
    {
        if (args.PulledUid == ent.Owner)
            Leave(ent, WGPerchEnd.Tipped);
    }

    private void OnOpened(Entity<WGPerchTakenComponent> ent, ref StorageAfterOpenEvent args)
    {
        Leave(ent.Comp.Sitter, WGPerchEnd.Tipped);
    }

    /// <summary>What a taken perch lets past isn't saved with it.</summary>
    private void OnBeforeSave(BeforeSerializationEvent ev)
    {
        _saved.Clear();
        var query = AllEntityQuery<WGPerchTakenComponent>();
        while (query.MoveNext(out var uid, out var taken))
        {
            for (var current = uid; current.IsValid(); current = Transform(current).ParentUid)
            {
                if (!ev.Entities.Contains(current))
                    continue;

                _saved.Add(taken.Sitter);
                break;
            }
        }

        foreach (var sitter in _saved)
        {
            Leave(sitter, WGPerchEnd.Saved);
        }
    }

    #endregion

    #region Shaking

    private void OnGetVerbs(Entity<WGPerchTakenComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !IsFurniture(ent))
            return;

        var user = args.User;
        var own = user == ent.Comp.Sitter;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString(own ? "wg-perch-verb-down" : "wg-perch-verb-shake"),
            Message = own ? null : Loc.GetString("wg-perch-verb-shake-message"),
            Icon = DownIcon,
            Act = own ? () => Leave(user) : () => TryShake(ent, user),
        });
    }

    /// <summary>Starts shaking someone's perch, which tips them off in the end.</summary>
    public bool TryShake(Entity<WGPerchTakenComponent> spot, EntityUid user)
    {
        if (user == spot.Comp.Sitter || !IsFurniture(spot))
            return false;

        var args = new DoAfterArgs(EntityManager, user, ShakeTime, new WGPerchShakeDoAfterEvent(), spot, target: spot)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };
        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-perch-shake", ("user", Identity.Entity(user, EntityManager)), ("spot", spot.Owner)),
            spot, PopupType.MediumCaution);
        return true;
    }

    private void OnShaken(Entity<WGPerchTakenComponent> ent, ref WGPerchShakeDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(args.User):user} shook {ToPrettyString(ent.Comp.Sitter):target} off {ToPrettyString(ent):entity}");
        Leave(ent.Comp.Sitter, WGPerchEnd.Tipped);
    }

    #endregion
}
