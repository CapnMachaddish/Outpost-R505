using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.OpenHands;
using Content.Shared._WG.Traits.Effects;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.Standing;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._WG.RaceOni.Kata;

/// <summary>Teaches a kata when its trait is picked.</summary>
public sealed partial class WGLearnKataEffect : BaseTraitEffect
{
    [DataField(required: true)]
    public WGKataKind Kata;

    public override void Apply(TraitEffectContext ctx)
    {
        ctx.EntMan.System<WGKataSystem>().Learn(ctx.Player, Kata);
    }
}

/// <summary>
/// Follows the steps of a kata and says when one is done. The melee system reports every blow, dodge and parry here, on the
/// server and on the client that made it, so the dots light up at once. What a finished kata does is the server's.
/// </summary>
public sealed partial class WGKataSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedEntityStorageSystem _storage = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StaminaSystem _stamina = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGMeleeCombatSystem _melee = default!;
    [Dependency] private WGMoveRulesSystem _rules = default!;
    [Dependency] private WGOpenHandsSystem _hands = default!;

    private static readonly ProtoId<TagPrototype> WallTag = "Wall";

    /// <summary>How far apart two can be to change places, in tiles.</summary>
    private const float SwapRange = 2.5f;

    /// <summary>How near someone has to be to be taken hold of, in tiles.</summary>
    private const float ArmRange = 1.5f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGKataComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGKataComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeAllEvent<WGKataGrabEvent>(OnGrab);
    }

    private void OnMapInit(Entity<WGKataComponent> ent, ref MapInitEvent args)
    {
        Refresh(ent);
    }

    private void OnState(Entity<WGKataComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Tell(ent);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGKataComponent>();
        while (query.MoveNext(out var uid, out var kata))
        {
            // A networked reference to someone who is gone makes every state sent of this body log an error.
            if (kata.Steps.Count > 0 && (now - kata.LastStep > kata.StepTime || kata.Target is { } target && TerminatingOrDeleted(target)))
                Clear(uid);
        }
    }

    #region Knowing

    /// <summary>Teaches a body a kata, if it can still take one in. It takes the place of one it has only by default.</summary>
    public void Learn(EntityUid uid, WGKataKind kind)
    {
        if (!TryComp<WGKataComponent>(uid, out var kata) || kata.Picked.Count >= kata.Max || kata.Picked.Contains(kind))
            return;

        kata.Picked.Add(kind);
        Refresh((uid, kata));
    }

    private void Refresh(Entity<WGKataComponent> ent)
    {
        ent.Comp.Known = ent.Comp.Picked.Concat(ent.Comp.Usual).Distinct().Take(ent.Comp.Max).ToList();
        Dirty(ent);
    }

    private static WGKataStep[] StepsOf(WGKataKind kind)
    {
        return kind switch
        {
            WGKataKind.PutAway => new[] { WGKataStep.Light, WGKataStep.Light, WGKataStep.Grab },
            WGKataKind.ChangePlaces => new[] { WGKataStep.Light, WGKataStep.Dodge, WGKataStep.Light },
            WGKataKind.HangUp => new[] { WGKataStep.Parry, WGKataStep.Light, WGKataStep.Grab },
            _ => new[] { WGKataStep.Heavy, WGKataStep.Light, WGKataStep.Dodge },
        };
    }

    #endregion

    #region Steps

    /// <summary>
    /// Notes a move made with two empty hands. Steps that lead into no kata they know fall away from the front. A move on
    /// someone else starts over.
    /// </summary>
    public void Step(EntityUid uid, WGKataStep step, EntityUid? target = null)
    {
        if (!TryComp<WGKataComponent>(uid, out var kata))
            return;

        if (!_hands.HasEmptyHands(uid) || target != null && !HasComp<MobStateComponent>(target))
        {
            Clear(uid);
            return;
        }

        var steps = new List<WGKataStep>();
        if (_timing.CurTime - kata.LastStep <= kata.StepTime && (target == null || kata.Target == null || kata.Target == target))
            steps.AddRange(kata.Steps);

        steps.Add(step);
        while (steps.Count > 0 && !kata.Known.Any(kind => Leads(kind, steps)))
        {
            steps.RemoveAt(0);
        }

        Set((uid, kata), steps, target ?? kata.Target);
    }

    /// <summary>Whether these are the first steps of a kata, with at least one to come.</summary>
    private static bool Leads(WGKataKind kind, List<WGKataStep> steps)
    {
        var whole = StepsOf(kind);
        return steps.Count < whole.Length && steps.SequenceEqual(whole.Take(steps.Count));
    }

    /// <summary>Forgets the steps so far: a parry, a dodge or too long a pause does it.</summary>
    public void Clear(EntityUid uid)
    {
        if (TryComp<WGKataComponent>(uid, out var kata) && (kata.Steps.Count > 0 || kata.Target != null))
            Set((uid, kata), new List<WGKataStep>(), null);
    }

    private void Set(Entity<WGKataComponent> ent, List<WGKataStep> steps, EntityUid? target)
    {
        ent.Comp.Steps = steps;
        ent.Comp.Target = steps.Count == 0 ? null : target;
        ent.Comp.LastStep = _timing.CurTime;
        Dirty(ent);
        Tell(ent);
    }

    private void Tell(Entity<WGKataComponent> ent)
    {
        var ev = new WGKataChangedEvent(ent.Comp.Steps.Count);
        RaiseLocalEvent(ent, ref ev);
    }

    #endregion

    #region The last step

    /// <summary>
    /// Ends a kata with this move, if one is due and can be done here. It costs stamina, and takes the place of the blow.
    /// </summary>
    public bool TryFinish(EntityUid uid, WGKataStep step, EntityUid? target = null)
    {
        if (!CanFinish(uid, step, target, out var kata, out var due))
            return false;

        var kind = due.Value;
        // A sweep is for everyone around, the others for the one they began with.
        var whom = kind == WGKataKind.Sweep ? null : kata.Target;
        _stamina.TakeStaminaDamage(uid, kata.Cost, visual: false, immediate: false);
        if (whom is { } one)
            Catch(one, kind, kata.Mercy);

        Clear(uid);
        var finished = new WGKataFinishedEvent(kind, whom);
        RaiseLocalEvent(uid, ref finished);
        return true;
    }

    /// <summary>Whether this move would end a kata now.</summary>
    public bool CanFinish(EntityUid uid, WGKataStep step, EntityUid? target)
    {
        return CanFinish(uid, step, target, out _, out _);
    }

    private bool CanFinish(EntityUid uid, WGKataStep step, EntityUid? target, [NotNullWhen(true)] out WGKataComponent? kata,
        [NotNullWhen(true)] out WGKataKind? due)
    {
        due = null;
        if (!TryComp(uid, out kata) || kata.Steps.Count != 2 || _timing.CurTime - kata.LastStep > kata.StepTime
            || target != null && kata.Target != target || !_hands.HasEmptyHands(uid)
            || TryComp<StaminaComponent>(uid, out var stamina) && stamina.StaminaDamage + kata.Cost >= stamina.CritThreshold)
            return false;

        foreach (var kind in kata.Known)
        {
            var whole = StepsOf(kind);
            if (whole[2] != step || !kata.Steps.SequenceEqual(whole.Take(2)))
                continue;

            if (kind == WGKataKind.Sweep ? !Swept((uid, kata)).Any() : kata.Target is not { } one || !CanDo((uid, kata), kind, one))
                return false;

            var attempt = new WGKataAttemptEvent(kind, kind == WGKataKind.Sweep ? null : kata.Target);
            RaiseLocalEvent(uid, ref attempt);
            if (attempt.Cancelled)
                return false;

            due = kind;
            return true;
        }

        return false;
    }

    private bool CanDo(Entity<WGKataComponent> ent, WGKataKind kind, EntityUid target)
    {
        // The hands have to reach them, and it has to be someone they may move at all.
        var reach = kind == WGKataKind.ChangePlaces ? SwapRange : ArmRange;
        if (!IsFair(target, kind) || _standing.IsDown(target) || !_rules.CanMove(ent, target)
            || !_interaction.InRangeUnobstructed(ent.Owner, target, reach))
            return false;

        return kind switch
        {
            WGKataKind.PutAway => LockerBehind(ent, target) != null,
            WGKataKind.HangUp => WallBehind(ent, target) != null,
            _ => true,
        };
    }

    /// <summary>Whether a kata can end on someone: alive, in a fight or armed, and not caught by the same one just now.</summary>
    public bool IsFair(EntityUid target, WGKataKind kind)
    {
        if (TerminatingOrDeleted(target) || !_mobState.IsAlive(target))
            return false;

        if (TryComp<WGKataCaughtComponent>(target, out var caught) && caught.Until.TryGetValue(kind, out var until) && _timing.CurTime < until)
            return false;

        return _melee.IsFighting(target) || _melee.HeldWeapon(target) is var held && held != target && HasComp<MeleeWeaponComponent>(held);
    }

    /// <summary>Everyone a sweep takes off their feet: near, standing, in a fight and without a guard up.</summary>
    public IEnumerable<EntityUid> Swept(Entity<WGKataComponent> ent)
    {
        foreach (var other in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(ent).Coordinates, ent.Comp.SweepRange))
        {
            if (other.Owner == ent.Owner || _standing.IsDown(other) || !IsFair(other, WGKataKind.Sweep) || !_rules.MayLayHandsOn(ent, other)
                || TryComp<WGMeleeCombatantComponent>(other, out var fighter) && fighter.Guarding
                || !_interaction.InRangeUnobstructed(ent.Owner, other.Owner, ent.Comp.SweepRange + 0.5f))
                continue;

            yield return other;
        }
    }

    /// <summary>Notes that someone was caught by a kata.</summary>
    public void Catch(EntityUid target, WGKataKind kind, TimeSpan mercy)
    {
        var caught = EnsureComp<WGKataCaughtComponent>(target);
        caught.Until[kind] = _timing.CurTime + mercy;
        Dirty(target, caught);
    }

    private Vector2? WayPast(EntityUid uid, EntityUid target)
    {
        var way = _transform.GetWorldPosition(target) - _transform.GetWorldPosition(uid);
        return way.LengthSquared() < 0.0001f ? null : Vector2.Normalize(way);
    }

    /// <summary>The nearest open locker or crate behind someone, as seen from the one who fights them.</summary>
    public EntityUid? LockerBehind(Entity<WGKataComponent> ent, EntityUid target)
    {
        if (WayPast(ent, target) is not { } way)
            return null;

        EntityUid? nearest = null;
        var best = ent.Comp.Behind;
        var from = _transform.GetWorldPosition(target);
        foreach (var uid in _lookup.GetEntitiesInRange(target, ent.Comp.Behind))
        {
            SharedEntityStorageComponent? storage = null;
            if (!_storage.ResolveStorage(uid, ref storage) || !storage.Open)
                continue;

            var offset = _transform.GetWorldPosition(uid) - from;
            var distance = offset.Length();
            if (distance >= best || distance > 0.1f && Vector2.Dot(offset / distance, way) < 0.5f
                || !_interaction.InRangeUnobstructed(target, uid, ent.Comp.Behind))
                continue;

            best = distance;
            nearest = uid;
        }

        return nearest;
    }

    /// <summary>How far behind someone the nearest wall is, if it is the first solid thing there.</summary>
    public float? WallBehind(Entity<WGKataComponent> ent, EntityUid target)
    {
        if (WayPast(ent, target) is not { } way)
            return null;

        var from = _transform.GetMapCoordinates(target);
        var ray = new CollisionRay(from.Position, way, (int) CollisionGroup.Impassable);
        // Asked for one hit, the engine gives any. All of them come nearest first.
        foreach (var hit in _physics.IntersectRay(from.MapId, ray, ent.Comp.Behind, target, returnOnFirstHit: false))
        {
            return _tags.HasTag(hit.HitEntity, WallTag) ? hit.Distance : null;
        }

        return null;
    }

    /// <summary>The heavy attack key ended a kata on the client. Its next press waits as after any blow.</summary>
    private void OnGrab(WGKataGrabEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } uid || !_melee.CanFight(uid) || _melee.IsAttackLocked(uid)
            || !TryComp<MeleeWeaponComponent>(uid, out var fists) || fists.NextAttack > _timing.CurTime || !TryFinish(uid, WGKataStep.Grab))
            return;

        fists.NextAttack = _timing.CurTime + TimeSpan.FromSeconds(1);
        Dirty(uid, fists);
    }

    #endregion
}
