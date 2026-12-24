using System.Linq;
using System.Numerics;
using Content.Server._CE.ZLevels.Core;
using Content.Server._WG.Hunting;
using Content.Server._WG.Numob;
using Content.Server.Administration.Logs;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.RaceFelionoid.Leap;
using Content.Shared._WG.Stealth;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.Buckle;
using Content.Shared.Clothing;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Jittering;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.StatusEffect;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceFelionoid.Leap;

/// <summary>
/// Stalk and leap. Used on someone, the action crouches the cat and shows everyone near what it is up to. Used on them again
/// after two seconds, it leaps in a straight line to where they stand. If they are still there they are held down for two
/// seconds, and if not the cat falls on its face. The leap does no damage and gets past nothing solid.
/// </summary>
public sealed partial class WGLeapSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private CEZLevelsSystem _zLevels = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StaminaSystem _stamina = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private WGCloakSystem _cloak = default!;
    [Dependency] private WGPreySystem _prey = default!;

    private static readonly ProtoId<TagPrototype> Hardsuit = "Hardsuit";
    private static readonly ProtoId<TagPrototype> SpaceSuit = "SuitEVA";

    private const string StunKey = "Stun";
    private const string KnockdownKey = "KnockedDown";

    /// <summary>How often a stalking cat is looked at.</summary>
    private static readonly TimeSpan LookInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>How near someone has to be to be shown a crouching cat, in tiles.</summary>
    private const float WarnRange = 10f;

    /// <summary>Below this much light a cat behind someone's back goes unseen. From 0 to 1.</summary>
    private const float DarkBelow = 0.2f;

    /// <summary>How far around the cat lights are looked for, in tiles.</summary>
    private const float LightRange = 10f;

    /// <summary>How closely the way is looked over, in tiles.</summary>
    private const float Step = 0.1f;

    /// <summary>How much of a body may brush along a wall without flying into it, in tiles.</summary>
    private const float Slack = 0.06f;

    /// <summary>How far short of the prey the cat comes down, in tiles.</summary>
    private const float Short = 0.35f;

    /// <summary>How far a throw may end from the spot it was meant for, in tiles.</summary>
    private const float Drift = 0.5f;

    /// <summary>How far apart the two can be while one holds the other down, in tiles.</summary>
    private const float HoldRange = 1.4f;

    /// <summary>The least damage of a single hit that knocks a cat off whoever it holds.</summary>
    private const int LoseGripDamage = 5;

    private readonly HashSet<Entity<FixturesComponent>> _near = new();
    private readonly HashSet<Entity<ActorComponent>> _watchers = new();
    private readonly List<Entity<WGStalkingComponent>> _stalkers = new();
    private readonly List<Entity<WGLeapingComponent>> _leapers = new();
    private readonly List<Entity<WGPinningComponent>> _pinners = new();
    private readonly List<Entity<WGPinnedComponent>> _pinned = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGStalkerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGStalkerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGStalkerComponent, WGStalkLeapActionEvent>(OnAction);
        SubscribeLocalEvent<WGStalkingComponent, ComponentShutdown>(OnStalkingShutdown);
        SubscribeLocalEvent<WGStalkingComponent, DamageChangedEvent>(OnHurt);
        SubscribeLocalEvent<WGStalkingComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGLeapingComponent, StopThrowEvent>(OnLanded);
        SubscribeLocalEvent<WGPinningComponent, DisarmAttemptEvent>(OnShoved);
        SubscribeLocalEvent<WGPinningComponent, WolfmedBodyHitEvent>(OnHit);
    }

    private void OnMapInit(Entity<WGStalkerComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGStalkerComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    private void OnAction(Entity<WGStalkerComponent> ent, ref WGStalkLeapActionEvent args)
    {
        // Handled starts the long wait, so only a leap does that.
        if (!args.Handled)
            args.Handled = TryUse(ent, args.Target);
    }

    /// <summary>Starts to stalk someone, or leaps onto them if that is who is being stalked. True for a leap.</summary>
    public bool TryUse(Entity<WGStalkerComponent> ent, EntityUid target)
    {
        if (HasComp<WGLeapingComponent>(ent) || HasComp<WGPinningComponent>(ent))
            return false;

        if (!TryComp<WGStalkingComponent>(ent, out var stalking))
        {
            TryStalk(ent, target);
            return false;
        }

        if (target == ent.Owner)
        {
            StandUp((ent, stalking), "wg-felionoid-leap-stop");
            return false;
        }

        if (target != stalking.Prey)
        {
            Tell(ent, "wg-felionoid-leap-other", stalking.Prey);
            return false;
        }

        return TryLeap(ent, stalking);
    }

    #region Stalking

    /// <summary>Crouches with an eye on someone, or tells the cat why not.</summary>
    public bool TryStalk(Entity<WGStalkerComponent> ent, EntityUid target)
    {
        if ((WhyNot(ent) ?? WhyNotPrey(ent, target)) is { } refusal)
        {
            Tell(ent, refusal, target);
            return false;
        }

        var now = _timing.CurTime;
        var stalking = EnsureComp<WGStalkingComponent>(ent);
        stalking.Prey = target;
        stalking.ReadyAt = now + ent.Comp.CrouchTime;
        stalking.EndsAt = now + ent.Comp.StalkTime;
        stalking.NextLook = now + LookInterval;
        Dirty(ent, stalking);
        _speed.RefreshMovementSpeedModifiers(ent);

        Tell(ent, "wg-felionoid-leap-crouch", target);
        Show((ent, stalking));
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} crouched to leap at {ToPrettyString(target):target}");
        return true;
    }

    /// <summary>Gives up the stalk. The wait after it keeps a cat from crouching and standing up over and over.</summary>
    private void StandUp(Entity<WGStalkingComponent> ent, string reason)
    {
        var prey = ent.Comp.Prey;
        RemComp<WGStalkingComponent>(ent);
        if (TryComp<WGStalkerComponent>(ent, out var stalker))
            _actions.SetIfBiggerCooldown(stalker.ActionEntity, stalker.RestTime);

        Tell(ent, reason, prey);
    }

    private void OnStalkingShutdown(Entity<WGStalkingComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _speed.RefreshMovementSpeedModifiers(ent);
    }

    /// <summary>A blow from anyone else gets a cat to its feet.</summary>
    private void OnHurt(Entity<WGStalkingComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased && args.Origin is { } origin && origin != ent.Owner)
            StandUp(ent, "wg-felionoid-leap-hurt");
    }

    private void OnExamined(Entity<WGStalkingComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-felionoid-leap-examine", ("cat", Identity.Entity(ent, EntityManager))));
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        _stalkers.Clear();
        var stalkers = EntityQueryEnumerator<WGStalkingComponent>();
        while (stalkers.MoveNext(out var uid, out var stalking))
        {
            if (now >= stalking.NextLook)
                _stalkers.Add((uid, stalking));
        }

        foreach (var ent in _stalkers)
        {
            ent.Comp.NextLook = now + LookInterval;
            Watch(ent, now);
        }

        // A flight that something else cut short, or that a pause ran through.
        _leapers.Clear();
        var leapers = EntityQueryEnumerator<WGLeapingComponent>();
        while (leapers.MoveNext(out var uid, out var leap))
        {
            if (now >= leap.LandBy || !HasComp<ThrownItemComponent>(uid))
                _leapers.Add((uid, leap));
        }

        foreach (var ent in _leapers)
        {
            Land(ent);
        }

        // Each side ends by itself, as the other may be deleted, or paused on another map, by then.
        _pinners.Clear();
        var pinners = EntityQueryEnumerator<WGPinningComponent>();
        while (pinners.MoveNext(out var uid, out var pinning))
        {
            if (now >= pinning.EndsAt || !CanHold((uid, pinning)))
                _pinners.Add((uid, pinning));
        }

        foreach (var ent in _pinners)
        {
            LetGo(ent);
        }

        _pinned.Clear();
        var held = EntityQueryEnumerator<WGPinnedComponent>();
        while (held.MoveNext(out var uid, out var pinned))
        {
            if (pinned.Held || now >= pinned.SafeUntil)
                _pinned.Add((uid, pinned));
        }

        foreach (var ent in _pinned)
        {
            if (now >= ent.Comp.SafeUntil)
                RemComp<WGPinnedComponent>(ent);
            else if (now >= ent.Comp.HeldUntil || !IsHeldBy(ent, ent.Comp.By))
                Release(ent);
        }
    }

    /// <summary>Checks that a stalking cat still can, and shows it to whoever sees it by now.</summary>
    private void Watch(Entity<WGStalkingComponent> ent, TimeSpan now)
    {
        if (!TryComp<WGStalkerComponent>(ent, out var stalker))
        {
            RemComp<WGStalkingComponent>(ent);
            return;
        }

        if (now >= ent.Comp.EndsAt)
        {
            StandUp(ent, "wg-felionoid-leap-tired");
            return;
        }

        if ((WhyNot((ent, stalker)) ?? WhyNotPrey((ent, stalker), ent.Comp.Prey)) is { } refusal)
        {
            StandUp(ent, refusal);
            return;
        }

        if (now >= ent.Comp.ReadyAt && !ent.Comp.ToldReady)
        {
            ent.Comp.ToldReady = true;
            Tell(ent, "wg-felionoid-leap-ready", ent.Comp.Prey);
        }

        Show(ent);
    }

    /// <summary>
    /// Lets everyone near who can see the cat read what it is doing, once each. Only someone with their back turned to it, in
    /// the dark, is not told.
    /// </summary>
    private void Show(Entity<WGStalkingComponent> ent)
    {
        // The haunches wiggle.
        _jitter.DoJitter(ent, LookInterval, true, 2f, 6f);

        var dark = _senses.LightAt(ent, LightRange, false, _timing.CurTime, DarkBelow) < DarkBelow;
        ShowTo(ent, ent.Comp.Prey, dark);

        _watchers.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, WarnRange, _watchers);
        foreach (var watcher in _watchers)
        {
            ShowTo(ent, watcher, dark);
        }
    }

    private void ShowTo(Entity<WGStalkingComponent> ent, EntityUid viewer, bool dark)
    {
        if (viewer == ent.Owner || ent.Comp.Warned.Contains(viewer) || dark && IsBackTurned(viewer, ent)
            || !_examine.InRangeUnOccluded(viewer, ent, WarnRange))
            return;

        ent.Comp.Warned.Add(viewer);
        var cat = Identity.Entity(ent, EntityManager);
        if (viewer == ent.Comp.Prey)
        {
            _popup.PopupEntity(Loc.GetString("wg-felionoid-leap-warn-prey", ("cat", cat)), ent, viewer, PopupType.LargeCaution);
            return;
        }

        _popup.PopupEntity(Loc.GetString("wg-felionoid-leap-warn", ("cat", cat), ("prey", Identity.Entity(ent.Comp.Prey, EntityManager))),
            ent, viewer, PopupType.MediumCaution);
    }

    private bool IsBackTurned(EntityUid viewer, EntityUid cat)
    {
        var way = _transform.GetWorldPosition(cat) - _transform.GetWorldPosition(viewer);
        return Vector2.Dot(_transform.GetWorldRotation(viewer).ToWorldVec(), way) < 0f;
    }

    #endregion

    #region Refusals

    /// <summary>What keeps a cat from stalking or leaping at all, or null.</summary>
    public string? WhyNot(Entity<WGStalkerComponent> ent)
    {
        if (!_mobState.IsAlive(ent) || !_blocker.CanConsciouslyPerformAction(ent) || HasComp<StunnedComponent>(ent))
            return "wg-felionoid-leap-out";

        if (IsDown(ent))
            return "wg-felionoid-leap-down";

        if (TryComp<CuffableComponent>(ent, out var cuffs) && !cuffs.CanStillInteract)
            return "wg-felionoid-leap-cuffed";

        if (TryComp<PullableComponent>(ent, out var pullable) && pullable.BeingPulled)
            return "wg-felionoid-leap-grabbed";

        if (_buckle.IsBuckled(ent) || _containers.IsEntityInContainer(ent) || !_blocker.CanMove(ent))
            return "wg-felionoid-leap-stuck";

        if (_gravity.IsWeightless(ent.Owner))
            return "wg-felionoid-leap-weightless";

        if (_cloak.IsCloaked(ent))
            return "wg-felionoid-leap-cloaked";

        if (HasComp<PacifiedComponent>(ent))
            return "wg-felionoid-leap-peaceful";

        if (_inventory.TryGetSlotEntity(ent, "shoes", out _))
            return "wg-felionoid-leap-shoes";

        // Someone carried or dragged along fills a hand as well.
        if (_hands.EnumerateHeld(ent).Any())
            return "wg-felionoid-leap-hands";

        if (IsTooHeavy(ent))
            return "wg-felionoid-leap-suit";

        return TryComp<StaminaComponent>(ent, out var stamina)
               && (stamina.Critical || _stamina.GetStaminaDamage(ent, stamina) + ent.Comp.Stamina >= stamina.CritThreshold)
            ? "wg-felionoid-leap-winded"
            : null;
    }

    /// <summary>A pressure suit, a modsuit's plating, or anything as slow to walk in as heavy armor.</summary>
    private bool IsTooHeavy(Entity<WGStalkerComponent> ent)
    {
        if (!_inventory.TryGetSlotEntity(ent, "outerClothing", out var suit))
            return false;

        return _tags.HasTag(suit.Value, Hardsuit) || _tags.HasTag(suit.Value, SpaceSuit) || HasComp<ModPartComponent>(suit)
               || TryComp<ClothingSpeedModifierComponent>(suit, out var drag)
               && MathF.Min(drag.WalkModifier, drag.SprintModifier) < ent.Comp.LightestDrag;
    }

    /// <summary>What keeps someone from being stalked or pinned, or null.</summary>
    public string? WhyNotPrey(Entity<WGStalkerComponent> ent, EntityUid prey)
    {
        // One answer for whoever can't be seen, or it would tell where a cloak is.
        if (prey == ent.Owner || TerminatingOrDeleted(prey) || !HasComp<MobStateComponent>(prey) || _cloak.IsCloaked(prey)
            || !_examine.InRangeUnOccluded(ent, prey, ent.Comp.SightRange))
            return "wg-felionoid-leap-unseen";

        // On the same floor, and not in a vehicle, in someone's arms or in a seat.
        var xform = Transform(prey);
        if (xform.GridUid is not { } grid || xform.ParentUid != grid || Transform(ent).GridUid != grid || _buckle.IsBuckled(prey))
            return "wg-felionoid-leap-ground";

        if (!_mobState.IsAlive(prey) || IsDown(prey) || HasComp<StunnedComponent>(prey))
            return "wg-felionoid-leap-prey-down";

        if (_prey.IsPet(prey))
            return "wg-felionoid-leap-pet";

        if (_prey.IsTooBig(prey, ent.Comp.MaxPreyMass, ent.Comp.MaxPreyHealth) || !CanStun(prey) && !HasComp<WGGameComponent>(prey))
            return "wg-felionoid-leap-big";

        return TryComp<WGPinnedComponent>(prey, out var pinned) && _timing.CurTime < pinned.SafeUntil
            ? "wg-felionoid-leap-again"
            : null;
    }

    private bool IsDown(EntityUid uid)
    {
        return _standing.IsDown(uid) || HasComp<KnockedDownComponent>(uid) || HasComp<WolfmedDownedComponent>(uid);
    }

    /// <summary>Whether a stun and a knockdown would take. Something that shrugs off either can't be held.</summary>
    private bool CanStun(EntityUid uid)
    {
        return _status.CanApplyEffect(uid, StunKey) && _status.CanApplyEffect(uid, KnockdownKey);
    }

    #endregion

    #region Leaping

    /// <summary>Leaps to where the prey stands now, or tells the cat why it can't yet.</summary>
    private bool TryLeap(Entity<WGStalkerComponent> ent, WGStalkingComponent stalking)
    {
        var prey = stalking.Prey;
        if (_timing.CurTime < stalking.ReadyAt)
        {
            Tell(ent, "wg-felionoid-leap-soon", prey);
            return false;
        }

        if ((WhyNot(ent) ?? WhyNotPrey(ent, prey)) is { } refusal)
        {
            Tell(ent, refusal, prey);
            return false;
        }

        var from = _transform.GetMapCoordinates(ent);
        var way = _transform.GetMapCoordinates(prey).Position - from.Position;
        var distance = way.Length();
        if (distance > ent.Comp.LeapRange)
        {
            Tell(ent, "wg-felionoid-leap-far", prey);
            return false;
        }

        var heading = distance > 0f ? way / distance : Vector2.Zero;
        var length = MathF.Max(0f, distance - Short);
        if (Transform(ent).GridUid is not { } grid || !IsWayClear(ent, grid, from, heading, length))
        {
            Tell(ent, "wg-felionoid-leap-blocked", prey);
            return false;
        }

        RemComp<WGStalkingComponent>(ent);
        _stamina.TakeStaminaDamage(ent, ent.Comp.Stamina, source: ent, visual: false,
            damageLimit: CompOrNull<StaminaComponent>(ent)?.CritThreshold - 1f);
        _audio.PlayPvs(ent.Comp.LeapSound, ent);
        Announce(ent, prey);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent.Owner):player} leapt at {ToPrettyString(prey):target}");

        var leap = EnsureComp<WGLeapingComponent>(ent);
        leap.Prey = prey;
        leap.Spot = Transform(prey).Coordinates;
        leap.End = _transform.ToCoordinates(grid, new MapCoordinates(from.Position + heading * length, from.MapId));
        leap.LandBy = _timing.CurTime + TimeSpan.FromSeconds(length / ent.Comp.LeapSpeed + 1f);

        // A running start would carry it past the spot that was looked over.
        _physics.SetLinearVelocity(ent, Vector2.Zero);
        if (length >= Step)
        {
            _throwing.TryThrow(ent, heading * length, ent.Comp.LeapSpeed, pushbackRatio: 0f, recoil: false, playSound: false, doSpin: false);
            // A throw rises a little where there are levels, which on top of stairs is enough to reach the next one.
            if (HasComp<CEZPhysicsComponent>(ent))
                _zLevels.SetZVelocity(ent.Owner, 0f);
        }

        if (!HasComp<ThrownItemComponent>(ent))
            Land((ent, leap));

        return true;
    }

    /// <summary>Tells everyone in view that the cat is in the air, whichever way they face.</summary>
    private void Announce(EntityUid cat, EntityUid prey)
    {
        var name = Identity.Entity(cat, EntityManager);
        _popup.PopupEntity(Loc.GetString("wg-felionoid-leap-go-prey", ("cat", name)), cat, prey, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("wg-felionoid-leap-go", ("cat", name), ("prey", Identity.Entity(prey, EntityManager))), cat,
            Filter.PvsExcept(cat).RemoveWhereAttachedEntity(viewer => viewer == prey), true, PopupType.MediumCaution);
    }

    /// <summary>Whether there is nothing solid and no missing floor on a straight line, and the whole of it is on one grid.</summary>
    private bool IsWayClear(EntityUid uid, EntityUid grid, MapCoordinates from, Vector2 heading, float length)
    {
        var steps = (int) MathF.Ceiling(length / Step);
        for (var step = 1; step <= steps; step++)
        {
            var along = MathF.Min(step * Step, length);
            if (!IsClear(uid, grid, new MapCoordinates(from.Position + heading * along, from.MapId)))
                return false;
        }

        return true;
    }

    /// <summary>Whether a body could stand on a spot of a grid without touching anything solid. Other bodies don't count.</summary>
    private bool IsClear(EntityUid uid, EntityUid grid, MapCoordinates spot)
    {
        if (!_map.TryFindGridAt(spot, out var found, out var gridComp) || found != grid
            || !_map.TryGetTileRef(found, gridComp, spot.Position, out var tile) || tile.Tile.IsEmpty
            || !TryComp<PhysicsComponent>(uid, out var body) || !TryComp<FixturesComponent>(uid, out var fixtures))
            return false;

        var radius = 0f;
        // A climb takes these off the body for as long as it lasts.
        var mask = (int) CollisionGroup.MobMask;
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            // Without a mask it is only there to be shot at, and may be wider than the body moves in.
            if (!fixture.Hard || fixture.CollisionMask == 0)
                continue;

            radius = MathF.Max(radius, fixture.Shape.Radius);
            mask |= fixture.CollisionMask;
        }

        _near.Clear();
        _lookup.GetEntitiesInRange(spot, MathF.Max(radius - Slack, Slack), _near, LookupFlags.Dynamic | LookupFlags.Static);
        foreach (var other in _near)
        {
            if (other.Owner == uid || !TryComp<PhysicsComponent>(other, out var otherBody) || !otherBody.CanCollide
                || otherBody.BodyType == BodyType.KinematicController)
                continue;

            foreach (var fixture in other.Comp.Fixtures.Values)
            {
                if (fixture.Hard && ((fixture.CollisionLayer & mask) != 0 || (fixture.CollisionMask & body.CollisionLayer) != 0))
                    return false;
            }
        }

        return true;
    }

    private void OnLanded(Entity<WGLeapingComponent> ent, ref StopThrowEvent args)
    {
        Land(ent);
    }

    /// <summary>Comes down on the planned spot, and onto the prey if it is still there. Everything else is a miss.</summary>
    private void Land(Entity<WGLeapingComponent> ent)
    {
        var leap = ent.Comp;
        RemComp<WGLeapingComponent>(ent);
        if (TerminatingOrDeleted(ent) || !TryComp<WGStalkerComponent>(ent, out var stalker)
            || _containers.IsEntityInContainer(ent) || _buckle.IsBuckled(ent))
            return;

        var cat = new Entity<WGStalkerComponent>(ent, stalker);
        if (!Arrive(ent, leap.End) || !CanPin(cat, leap) || !TryPin(cat, leap.Prey))
            Miss(cat);
    }

    /// <summary>Settles a body on the spot it was thrown at, as throws end a little off. False if it was stopped on the way.</summary>
    private bool Arrive(EntityUid uid, EntityCoordinates end)
    {
        if (!_transform.IsValid(end) || Transform(uid).GridUid != end.EntityId
            || !end.TryDistance(EntityManager, _transform, Transform(uid).Coordinates, out var off) || off > Drift
            || !IsClear(uid, end.EntityId, _transform.ToMapCoordinates(end)))
            return false;

        _transform.SetCoordinates(uid, end);
        _physics.SetLinearVelocity(uid, Vector2.Zero);
        return true;
    }

    private bool CanPin(Entity<WGStalkerComponent> ent, WGLeapingComponent leap)
    {
        return _mobState.IsAlive(ent) && !HasComp<StunnedComponent>(ent) && !IsDown(ent)
               && WhyNotPrey(ent, leap.Prey) == null
               && leap.Spot.TryDistance(EntityManager, _transform, Transform(leap.Prey).Coordinates, out var moved)
               && moved <= ent.Comp.CatchRange
               && _interaction.InRangeUnobstructed(ent.Owner, leap.Prey, HoldRange);
    }

    private void Miss(Entity<WGStalkerComponent> ent)
    {
        _physics.SetLinearVelocity(ent, Vector2.Zero);
        _stun.TryKnockdown(ent, ent.Comp.MissTime, true);
        _popup.PopupEntity(Loc.GetString("wg-felionoid-leap-miss"), ent, ent, PopupType.MediumCaution);
    }

    #endregion

    #region Pinning

    /// <summary>Holds someone down. They can still talk, and nobody can do it to them again for a while.</summary>
    private bool TryPin(Entity<WGStalkerComponent> ent, EntityUid prey)
    {
        var stunned = CanStun(prey);
        if (stunned && !_stun.TryParalyze(prey, ent.Comp.PinTime, true))
            return false;

        var until = _timing.CurTime + ent.Comp.PinTime;
        var pinned = EnsureComp<WGPinnedComponent>(prey);
        pinned.By = ent;
        pinned.HeldUntil = until;
        pinned.SafeUntil = until + ent.Comp.PinRest;
        pinned.StunEnd = stunned ? EndOf(prey, StunKey) : null;
        pinned.KnockdownEnd = stunned ? EndOf(prey, KnockdownKey) : null;
        // Whoever is good at shaking off a stun shakes this off as early.
        if (pinned.StunEnd is { } stunEnd && stunEnd < until)
            pinned.HeldUntil = stunEnd;

        pinned.Held = true;
        Dirty(prey, pinned);
        _blocker.UpdateCanMove(prey);

        var pinning = EnsureComp<WGPinningComponent>(ent);
        pinning.Prey = prey;
        pinning.EndsAt = pinned.HeldUntil;
        pinning.HandsFull = HasComp<HumanoidAppearanceComponent>(prey);
        Dirty(ent, pinning);

        var cat = Identity.Entity(ent, EntityManager);
        Tell(ent, "wg-felionoid-leap-pin", prey);
        _popup.PopupEntity(Loc.GetString("wg-felionoid-leap-pin-prey", ("cat", cat)), prey, prey, PopupType.LargeCaution);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent.Owner):player} pinned {ToPrettyString(prey):target}");
        return true;
    }

    /// <summary>
    /// Whether a cat still has hold of its prey. A stun, a fall or a step away and it hasn't, nor if the prey is gone.
    /// </summary>
    private bool CanHold(Entity<WGPinningComponent> ent)
    {
        var prey = ent.Comp.Prey;
        return !TerminatingOrDeleted(prey) && !Paused(prey) && TryComp<WGPinnedComponent>(prey, out var pinned) && pinned.Held
               && pinned.By == ent.Owner && _mobState.IsAlive(ent) && !HasComp<StunnedComponent>(ent) && !IsDown(ent)
               && _transform.InRange(Transform(ent).Coordinates, Transform(prey).Coordinates, HoldRange);
    }

    private bool IsHeldBy(EntityUid prey, EntityUid cat)
    {
        return !TerminatingOrDeleted(cat) && !Paused(cat) && TryComp<WGPinningComponent>(cat, out var pinning) && pinning.Prey == prey;
    }

    /// <summary>Any shove that reaches the cat gets it off, whether or not it wins. The one it holds can't do that.</summary>
    private void OnShoved(Entity<WGPinningComponent> ent, ref DisarmAttemptEvent args)
    {
        if (args.DisarmerUid != ent.Comp.Prey && args.DisarmerUid != ent.Owner)
            KnockOff(ent);
    }

    private void OnHit(Entity<WGPinningComponent> ent, ref WolfmedBodyHitEvent args)
    {
        if (args.Damage >= LoseGripDamage)
            KnockOff(ent);
    }

    private void KnockOff(Entity<WGPinningComponent> ent)
    {
        LetGo(ent);
        _popup.PopupEntity(Loc.GetString("wg-felionoid-leap-lost"), ent, ent, PopupType.MediumCaution);
    }

    /// <summary>Ends a hold from the cat's side. It gets its hands back even if there is no prey any more.</summary>
    private void LetGo(Entity<WGPinningComponent> ent)
    {
        var prey = ent.Comp.Prey;
        RemComp<WGPinningComponent>(ent);
        if (!TerminatingOrDeleted(prey) && TryComp<WGPinnedComponent>(prey, out var pinned) && pinned.Held && pinned.By == ent.Owner)
            Release((prey, pinned));
    }

    /// <summary>Lets go. A stun or a knockdown from anything else stays.</summary>
    private void Release(Entity<WGPinnedComponent> ent)
    {
        ent.Comp.Held = false;
        Dirty(ent);
        if (TryComp<WGPinningComponent>(ent.Comp.By, out var pinning) && pinning.Prey == ent.Owner)
            RemComp<WGPinningComponent>(ent.Comp.By);

        EndStatus(ent, StunKey, ent.Comp.StunEnd);
        EndStatus(ent, KnockdownKey, ent.Comp.KnockdownEnd);
        _blocker.UpdateCanMove(ent);
    }

    private TimeSpan? EndOf(EntityUid uid, string key)
    {
        return _status.TryGetTime(uid, key, out var time) ? time.Value.Item2 : null;
    }

    private void EndStatus(EntityUid uid, string key, TimeSpan? end)
    {
        if (end != null && EndOf(uid, key) == end)
            _status.TryRemoveStatusEffect(uid, key);
    }

    #endregion

    private void Tell(EntityUid cat, string message, EntityUid prey)
    {
        var name = TerminatingOrDeleted(prey) ? cat : prey;
        _popup.PopupEntity(Loc.GetString(message, ("prey", Identity.Entity(name, EntityManager))), cat, cat);
    }
}
