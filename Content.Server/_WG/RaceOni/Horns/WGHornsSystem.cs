using System.Numerics;
using Content.Server._WG.RaceOni.OpenHands;
using Content.Server.Actions;
using Content.Server.Administration.Logs;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.Horns;
using Content.Shared._WG.RaceOni.Tripod;
using Content.Shared._WG.RMCCore.Tackle;
using Content.Shared.ActionBlocker;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Gravity;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Standing;
using Content.Shared.Throwing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceOni.Horns;

/// <summary>
/// A charge down a lane that everyone sees a second ahead. The first fighter in it rides along on the horns. At the end of
/// it stands a wall, and then the horns are stuck, or nothing, and then they stop.
/// </summary>
public sealed partial class WGHornsSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StaminaSystem _stamina = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private WGMeleeCombatSystem _melee = default!;
    [Dependency] private WGOniStrengthSystem _strength = default!;
    [Dependency] private WGPersonMoveSystem _move = default!;

    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    /// <summary>A lane shorter than this isn't worth lowering the head for.</summary>
    private const float Shortest = 1f;

    /// <summary>How far they can be moved off the mark before they run, in tiles.</summary>
    private const float Nudge = 0.4f;

    /// <summary>How near something solid has to be at the end for the horns to be in it.</summary>
    private const float WallReach = 0.4f;

    private readonly HashSet<Entity<MobStateComponent>> _ahead = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHornsComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGHornsComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGHornsComponent, WGHornsActionEvent>(OnAction);
        SubscribeLocalEvent<WGHornsComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGHornsStuckComponent, InteractHandEvent>(OnHand);
        SubscribeLocalEvent<WGHornsStuckComponent, CMDisarmEvent>(OnShoved);
        SubscribeLocalEvent<WGHornsStuckComponent, ExaminedEvent>(OnExamined);
    }

    private void OnMapInit(Entity<WGHornsComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGHornsComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
        if (TerminatingOrDeleted(ent))
            return;

        RemComp<WGChargingComponent>(ent);
        RemComp<WGHornsStuckComponent>(ent);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var charging = EntityQueryEnumerator<WGChargingComponent, WGHornsComponent>();
        while (charging.MoveNext(out var uid, out var charge, out var horns))
        {
            if (charge.UnderWay)
                Run((uid, horns), charge, now);
            else if (!_strength.CanKeep(uid) || _strength.IsCarriedOrPulled(uid) || HasComp<PacifiedComponent>(uid) || HasMoved(uid, charge))
                RemComp<WGChargingComponent>(uid);
            else if (now >= charge.Goes)
                Go((uid, horns), charge, now);
        }

        var stuck = EntityQueryEnumerator<WGHornsStuckComponent>();
        while (stuck.MoveNext(out var uid, out var comp))
        {
            if (now < comp.Until && !_mobState.IsIncapacitated(uid) && !_standing.IsDown(uid))
                continue;

            RemComp<WGHornsStuckComponent>(uid);
            _popup.PopupEntity(Loc.GetString("wg-oni-horns-free", ("user", Identity.Entity(uid, EntityManager))), uid);
        }
    }

    #region The charge

    private void OnAction(Entity<WGHornsComponent> ent, ref WGHornsActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TryCharge(ent);
    }

    /// <summary>Lowers their head, or says why not.</summary>
    public bool TryCharge(Entity<WGHornsComponent> ent)
    {
        var here = _transform.GetMapCoordinates(ent);
        var way = _transform.GetWorldRotation(ent).ToWorldVec();
        var length = 0f;
        var reason = !_strength.CanKeep(ent) || _strength.IsCarriedOrPulled(ent) || HasComp<WGHornsStuckComponent>(ent)
                     || HasComp<WGChargingComponent>(ent) || HasComp<WGPlantedComponent>(ent) || !_strength.CanBegin(ent, 0f, out _, freed: 2)
                     || !_blocker.CanAttack(ent, disarm: true) && !HasComp<PacifiedComponent>(ent) ? "wg-oni-refuse-out"
            : _timing.CurTime < ent.Comp.Ready ? "wg-oni-horns-wait"
            : HasComp<PacifiedComponent>(ent) ? "wg-oni-horns-peace"
            : _gravity.IsWeightless(ent.Owner) || (length = _move.Room(ent, here, way, ent.Comp.Distance, out _)) < Shortest ? "wg-oni-horns-no-room"
            : TryComp<StaminaComponent>(ent, out var pool) && pool.CritThreshold - pool.StaminaDamage <= ent.Comp.Stamina ? "wg-oni-refuse-tired"
            : null;
        if (reason != null)
        {
            _popup.PopupEntity(Loc.GetString(reason), ent, ent);
            return false;
        }

        _melee.LowerGuard(ent);
        if (TryComp<WGMeleeCombatantComponent>(ent, out var fighter))
            _melee.EndWindup((ent.Owner, fighter));

        _stamina.TakeStaminaDamage(ent, ent.Comp.Stamina, visual: false);
        var now = _timing.CurTime;
        var charge = new WGChargingComponent
        {
            Start = _transform.GetMoverCoordinates(ent),
            Way = way,
            Length = length,
            Lowered = now,
            Goes = now + ent.Comp.LowerTime,
        };
        AddComp(ent.Owner, charge);
        ent.Comp.Ready = now + ent.Comp.Cooldown;
        _actions.SetCooldown(ent.Comp.ActionEntity, ent.Comp.Cooldown);
        _audio.PlayPvs(ent.Comp.StartSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-oni-horns-lower", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.MediumCaution);
        return true;
    }

    private bool HasMoved(EntityUid uid, WGChargingComponent charge)
    {
        if (!charge.Start.IsValid(EntityManager))
            return true;

        var here = _transform.GetMapCoordinates(uid);
        var start = _transform.ToMapCoordinates(charge.Start);
        return here.MapId != start.MapId || (here.Position - start.Position).Length() > Nudge;
    }

    private void Go(Entity<WGHornsComponent> ent, WGChargingComponent charge, TimeSpan now)
    {
        // A door may have shut in the meantime, or a floor gone.
        var length = MathF.Min(charge.Length, _move.Room(ent, _transform.GetMapCoordinates(ent), charge.Way, charge.Length, out _));
        charge.UnderWay = true;
        charge.Ends = now + TimeSpan.FromSeconds(length / ent.Comp.Speed + 0.1f);
        charge.Length = length;
        Dirty(ent, charge);
        if (length > 0.1f)
            _throwing.TryThrow(ent, charge.Way * length, ent.Comp.Speed, null, pushbackRatio: 0f, recoil: false, animated: false, playSound: false, doSpin: false);
    }

    private void Run(Entity<WGHornsComponent> ent, WGChargingComponent charge, TimeSpan now)
    {
        var here = _transform.GetMapCoordinates(ent);
        var start = _transform.ToMapCoordinates(charge.Start);
        var gone = Vector2.Dot(here.Position - start.Position, charge.Way);
        if (now >= charge.Ends || !HasComp<ThrownItemComponent>(ent) || here.MapId != start.MapId || !_mobState.IsAlive(ent))
        {
            Stop(ent, charge, gone);
            return;
        }

        if (charge.Caught != null)
            return;

        _ahead.Clear();
        _lookup.GetEntitiesInRange(here, ent.Comp.Reach, _ahead);
        foreach (var other in _ahead)
        {
            if (other.Owner == ent.Owner || _mobState.IsDead(other) || _standing.IsDown(other) || !IsInLane(ent, charge, other, here)
                || !charge.Passed.Add(other))
                continue;

            if (Meet(ent, charge, other, charge.Length - gone))
                return;
        }
    }

    /// <summary>Whether someone stands ahead of the horns, within the lane as it is painted and with nothing in between.</summary>
    private bool IsInLane(Entity<WGHornsComponent> ent, WGChargingComponent charge, EntityUid other, MapCoordinates here)
    {
        var offset = _transform.GetWorldPosition(other) - here.Position;
        return Vector2.Dot(offset, charge.Way) >= 0f && !_containers.IsEntityInContainer(other)
               && MathF.Abs(Vector2.Dot(offset, new Vector2(-charge.Way.Y, charge.Way.X))) <= WGChargingComponent.HalfWidth
               && _interaction.InRangeUnobstructed(ent.Owner, other, ent.Comp.Reach);
    }

    /// <summary>What happens to someone in the lane. True if they are on the horns now.</summary>
    private bool Meet(Entity<WGHornsComponent> ent, WGChargingComponent charge, EntityUid other, float left)
    {
        if (TryComp<WGMeleeCombatantComponent>(other, out var fighter) && _timing.CurTime < fighter.EvadeUntil)
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-horns-dodged", ("target", Identity.Entity(other, EntityManager))), other);
            return false;
        }

        if (!_melee.IsFighting(other))
        {
            // Out of the way, to whichever side they stand on.
            var side = new Vector2(-charge.Way.Y, charge.Way.X);
            var offset = _transform.GetWorldPosition(other) - _transform.GetWorldPosition(ent);
            _move.TrySend(ent, other, Vector2.Dot(offset, side) < 0f ? -side : side, 1f, 4.5f);
            return false;
        }

        if (!_move.TrySend(ent, other, charge.Way, MathF.Max(left, 0f), ent.Comp.Speed))
            return false;

        charge.Caught = other;
        var hurt = new DamageSpecifier(_proto.Index(Blunt), FixedPoint2.New(ent.Comp.Damage));
        _damage.TryChangeDamage(other, hurt, origin: ent.Owner);
        _audio.PlayPvs(ent.Comp.StartSound, other);
        _popup.PopupEntity(Loc.GetString("wg-oni-horns-catch", ("user", Identity.Entity(ent, EntityManager)), ("target", Identity.Entity(other, EntityManager))),
            other, PopupType.MediumCaution);
        _adminLog.Add(LogType.Throw, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} charged into {ToPrettyString(other):target}");
        return true;
    }

    private void Stop(Entity<WGHornsComponent> ent, WGChargingComponent charge, float gone)
    {
        RemComp<WGChargingComponent>(ent);
        _physics.SetLinearVelocity(ent, Vector2.Zero);
        var start = _transform.ToMapCoordinates(charge.Start);
        var here = _transform.GetMapCoordinates(ent);
        if (here.MapId != start.MapId)
            return;

        // A little too far is put right, never the other way.
        if (gone > charge.Length)
        {
            here = new MapCoordinates(start.Position + charge.Way * charge.Length, start.MapId);
            _transform.SetMapCoordinates(ent, here);
        }

        _move.Room(ent, here, charge.Way, WallReach, out var wall);
        if (wall && _mobState.IsAlive(ent) && !_standing.IsDown(ent))
            GetStuck(ent);
    }

    #endregion

    #region Stuck

    /// <summary>Has their horns in a wall. They are open to anyone until they pull loose.</summary>
    public void GetStuck(Entity<WGHornsComponent> ent)
    {
        var stuck = EnsureComp<WGHornsStuckComponent>(ent);
        stuck.Until = _timing.CurTime + ent.Comp.StuckTime;
        _melee.Expose(ent, null, ent.Comp.StuckTime);
        _audio.PlayPvs(ent.Comp.WallSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-oni-horns-stuck", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.LargeCaution);
    }

    private void OnHand(Entity<WGHornsStuckComponent> ent, ref InteractHandEvent args)
    {
        if (!args.Handled)
            args.Handled = TryHold(ent, args.User);
    }

    /// <summary>In combat mode an empty hand shoves. From behind that is a good grip.</summary>
    private void OnShoved(Entity<WGHornsStuckComponent> ent, ref CMDisarmEvent args)
    {
        if (!args.Handled)
            args.Handled = TryHold(ent, args.User);
    }

    /// <summary>Someone behind them takes them by the horns, once.</summary>
    public bool TryHold(Entity<WGHornsStuckComponent> ent, EntityUid user)
    {
        if (ent.Comp.Held || user == ent.Owner || !TryComp<WGHornsComponent>(ent, out var horns) || !_strength.CanKeep(user))
            return false;

        var offset = _transform.GetWorldPosition(user) - _transform.GetWorldPosition(ent);
        if (Vector2.Dot(offset, _transform.GetWorldRotation(ent).ToWorldVec()) > 0f)
            return false;

        ent.Comp.Held = true;
        ent.Comp.Until += horns.HeldTime;
        _melee.Expose(ent, null, ent.Comp.Until - _timing.CurTime);
        _popup.PopupEntity(Loc.GetString("wg-oni-horns-held", ("user", Identity.Entity(user, EntityManager)), ("target", Identity.Entity(ent, EntityManager))),
            ent, PopupType.Medium);
        return true;
    }

    private void OnExamined(Entity<WGHornsStuckComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-oni-horns-examine", ("user", Identity.Entity(ent, EntityManager))));
    }

    private void OnRejuvenate(Entity<WGHornsComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.Ready = TimeSpan.Zero;
        _actions.ClearCooldown(ent.Comp.ActionEntity);
        RemComp<WGHornsStuckComponent>(ent);
    }

    #endregion
}
