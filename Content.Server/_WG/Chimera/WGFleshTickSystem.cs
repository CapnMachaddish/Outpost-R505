using System.Linq;
using System.Numerics;
using Content.Shared._CE.ZLevels.Damage;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Chimera;
using Content.Shared._WG.Wolfmed.Targeting;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Chimera;

/// <summary>Runs flesh tick leaping, latching, feeding and retirement.</summary>
public sealed partial class WGFleshTickSystem : EntitySystem
{
    private static readonly ProtoId<TagPrototype> ChimeraTag = "Chimera";
    private static readonly ProtoId<NpcFactionPrototype> ChimeraFaction = "Chimera";
    private const string Letoferol = "Letoferol";
    private const string NaturalLetoferol = "NaturalLetoferol";
    private static readonly SoundSpecifier BiteSound = new SoundCollectionSpecifier("WGFleshTickBite");
    private static readonly SoundSpecifier HuntSound = new SoundCollectionSpecifier("WGFleshTickHunt");
    private static readonly SoundSpecifier DieSound = new SoundCollectionSpecifier("WGFleshTickDie");
    private static readonly TargetBodyPart[] TargetParts =
    {
        TargetBodyPart.Head,
        TargetBodyPart.Torso,
        TargetBodyPart.LeftArm,
        TargetBodyPart.LeftHand,
        TargetBodyPart.RightArm,
        TargetBodyPart.RightHand,
        TargetBodyPart.LeftLeg,
        TargetBodyPart.LeftFoot,
        TargetBodyPart.RightLeg,
        TargetBodyPart.RightFoot,
    };

    private static readonly Direction[] PutDownSides = { Direction.South, Direction.West, Direction.East, Direction.North };

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(0.2);
    private static readonly TimeSpan LeapLandingGrace = TimeSpan.FromSeconds(0.5);

    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private ReactiveSystem _reactive = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private WoundTargetResolver _targets = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedProjectileSystem _projectiles = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;

    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGFleshTickComponent, AttemptMeleeEvent>(OnAttemptMelee);
        SubscribeLocalEvent<WGFleshTickComponent, MeleeHitEvent>(OnMeleeHit);
        SubscribeLocalEvent<WGFleshTickComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGFleshTickComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<WGFleshTickComponent, ThrowDoHitEvent>(OnThrowHit);
        SubscribeLocalEvent<WGFleshTickComponent, LandEvent>(OnLand);
        SubscribeLocalEvent<WGFleshTickComponent, CEZFallingDamageCalculateEvent>(OnFallDamage);
        SubscribeLocalEvent<WGFleshTickComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<WGFleshTickComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGFleshTickComponent, WGFleshTickPullOffDoAfterEvent>(OnPulledOff);
        SubscribeLocalEvent<WGFleshTickComponent, DamageChangedEvent>(OnDamageChanged);
        SubscribeLocalEvent<WGFleshTickComponent, MobStateChangedEvent>(OnMobStateChanged);
    }

    private void OnAttemptMelee(Entity<WGFleshTickComponent> ent, ref AttemptMeleeEvent args)
    {
        if (ent.Comp.Host != null || _timing.CurTime < ent.Comp.ResumeBitingAt)
            args.Cancelled = true;
    }

    private void OnMeleeHit(Entity<WGFleshTickComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || args.User != ent.Owner || ent.Comp.Host != null ||
            _timing.CurTime < ent.Comp.ResumeBitingAt)
            return;

        foreach (var target in args.HitEntities)
        {
            // The melee weapon already plays the bite sound; leap latches play their own.
            if (TryLatch(ent, target, playSound: false))
                break;
        }
    }

    private void OnTerminating(Entity<WGFleshTickComponent> ent, ref EntityTerminatingEvent args)
    {
        if (ent.Comp.Host is { } host && !TerminatingOrDeleted(host) &&
            TryComp<EmbeddedContainerComponent>(host, out var container))
        {
            container.EmbeddedObjects.Remove(ent.Owner);
            Dirty(host, container);
        }
        ClearLatch(ent.Comp);
    }

    private void OnMapInit(Entity<WGFleshTickComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.SpawnedAt = _timing.CurTime;
        ent.Comp.NextLeap = _timing.CurTime;
        ScheduleHunt(ent.Comp);
    }

    private void OnThrowHit(Entity<WGFleshTickComponent> ent, ref ThrowDoHitEvent args)
    {
        if (!ent.Comp.Leaping)
            return;

        ent.Comp.Leaping = false;
        TryLatch(ent, args.Target);
    }

    private void OnLand(Entity<WGFleshTickComponent> ent, ref LandEvent args)
    {
        if (ent.Comp.Leaping)
            ent.Comp.LeapLandsBy = _timing.CurTime + LeapLandingGrace;

        ent.Comp.Leaping = false;
    }

    // A throw arcs through the z-level, so a missed leap comes down fast enough to count as a fall.
    private void OnFallDamage(Entity<WGFleshTickComponent> ent, ref CEZFallingDamageCalculateEvent args)
    {
        var now = _timing.CurTime;
        if (args.Fallen != ent.Owner || !(ent.Comp.Leaping && now < ent.Comp.NextLeap || now <= ent.Comp.LeapLandsBy))
            return;

        args.DamageMultiplier = 0f;
        args.StunMultiplier = 0f;
    }

    private void OnInteractHand(Entity<WGFleshTickComponent> ent, ref InteractHandEvent args)
    {
        ent.Comp.ProtectedFromRetirement = true;
        if (args.Handled || ent.Comp.Host == null)
            return;

        args.Handled = true;
        TryStartPullOff(ent, args.User);
    }

    // Alt-clicking a verb works in combat mode, where a plain click attacks instead.
    private void OnGetVerbs(Entity<WGFleshTickComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract || ent.Comp.Host == null ||
            args.User == ent.Owner)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-flesh-tick-pull-off-verb"),
            Priority = 10,
            Act = () => TryStartPullOff(ent, user),
        });
    }

    private void OnPulledOff(Entity<WGFleshTickComponent> ent, ref WGFleshTickPullOffDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.Host is not { } host)
            return;

        args.Handled = RemoveFromHost(ent, host);
        if (args.Handled)
            PutDownBeside(ent, host);
    }

    /// <summary>Puts a tick just pulled off down where it can be seen to be off, on the first side with room for it.</summary>
    private void PutDownBeside(Entity<WGFleshTickComponent> tick, EntityUid host)
    {
        var origin = _transform.GetMapCoordinates(host);
        foreach (var side in PutDownSides)
        {
            var beside = origin.Offset(side.ToVec() * tick.Comp.PutDownDistance);
            if (!_interaction.InRangeUnobstructed(host, beside, tick.Comp.PutDownDistance + 0.1f))
                continue;

            _transform.SetWorldPosition(tick.Owner, beside.Position);
            return;
        }
    }

    /// <summary>Starts pulling a latched tick off its host, who may be the user or somebody else.</summary>
    public bool TryStartPullOff(Entity<WGFleshTickComponent> tick, EntityUid user)
    {
        if (tick.Comp.Host == null)
            return false;

        var hasHands = TryComp<HandsComponent>(user, out var hands);
        if (hasHands && !_hands.TryGetEmptyHand(user, out _, hands))
        {
            _popup.PopupEntity(Loc.GetString("wg-flesh-tick-pull-off-no-hand"), user, user);
            return false;
        }

        // The bite itself must not break the pull, and one pair of hands pulls one tick at a time.
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager,
            user,
            tick.Comp.PullOffDelay,
            new WGFleshTickPullOffDoAfterEvent(),
            tick.Owner,
            target: tick.Owner)
        {
            NeedHand = hasHands,
            BreakOnHandChange = false,
            BreakOnDropItem = false,
            DistanceThreshold = 2f,
            CancelDuplicate = false,
            DuplicateCondition = DuplicateConditions.SameEvent,
        });
    }

    private void OnDamageChanged(Entity<WGFleshTickComponent> ent, ref DamageChangedEvent args)
    {
        if (args.Damageable.TotalDamage > 0)
            ent.Comp.ProtectedFromRetirement = true;
    }

    private void OnMobStateChanged(Entity<WGFleshTickComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        if (!ent.Comp.DeathSoundPlayed)
        {
            ent.Comp.DeathSoundPlayed = true;
            _audio.PlayPvs(DieSound, ent.Owner, AudioParams.Default.WithMaxDistance(12f));
        }

        Detach(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextUpdate)
            return;
        _nextUpdate = now + UpdateInterval;

        var query = EntityQueryEnumerator<WGFleshTickComponent>();
        while (query.MoveNext(out var uid, out var component))
        {
            if (TerminatingOrDeleted(uid) || MetaData(uid).EntityPaused)
                continue;

            ProtectIfClaimed(uid, component);

            if (!_mobState.IsAlive(uid))
                continue;

            if (TryComp<EmbeddableProjectileComponent>(uid, out var embedded) && embedded.EmbeddedIntoUid is { } host)
            {
                if (component.Host != host || !IsAttachedHostValid((uid, component), host))
                {
                    Detach((uid, component));
                    continue;
                }

                if (now >= component.NextPulse)
                {
                    Pulse((uid, component));
                    component.NextPulse = now + TimeSpan.FromSeconds(component.PulseInterval);
                }
                continue;
            }

            ClearLatch(component);
            if (_containers.IsEntityInContainer(uid) || HasComp<ActorComponent>(uid))
                continue;
            if (component.Leaping)
                continue;

            if (ShouldRetire(uid, component, now))
            {
                QueueDel(uid);
                continue;
            }

            if (now >= component.NextHuntSound)
            {
                _audio.PlayPvs(HuntSound, uid, AudioParams.Default.WithMaxDistance(12f));
                ScheduleHunt(component);
            }

            if (now < component.NextLeap || FindLeapTarget(uid, component) is not { } target)
                continue;

            BeginLeap((uid, component), target);
        }
    }

    public bool CanLatch(Entity<WGFleshTickComponent> tick, EntityUid target)
    {
        if (TerminatingOrDeleted(tick.Owner) || !_mobState.IsAlive(tick.Owner))
            return false;
        if (TryComp<EmbeddableProjectileComponent>(tick, out var tickEmbedded) && tickEmbedded.EmbeddedIntoUid != null)
            return false;
        if (target == tick.Owner || TerminatingOrDeleted(target) || !_mobState.IsAlive(target))
            return false;
        if (_tags.HasTag(target, ChimeraTag))
            return false;
        if (_factions.IsMember(target, ChimeraFaction))
            return false;
        if (!HasComp<BloodstreamComponent>(target) || !TargetParts.Any(part => HasBodyPart(target, part)))
            return false;

        if (!TryComp<EmbeddedContainerComponent>(target, out var container))
            return true;

        var count = 0;
        foreach (var embedded in container.EmbeddedObjects)
        {
            if (HasComp<WGFleshTickComponent>(embedded) && ++count >= tick.Comp.MaxTicksPerHost)
                return false;
        }
        return true;
    }

    public bool TryLatch(Entity<WGFleshTickComponent> tick, EntityUid target, bool playSound = true)
    {
        if (!CanLatch(tick, target) || !TrySelectBodyPart(target, out var targetPart))
            return false;

        tick.Comp.Host = target;
        tick.Comp.TargetPart = targetPart;
        tick.Comp.NextPulse = _timing.CurTime + TimeSpan.FromSeconds(tick.Comp.PulseInterval);

        var hit = new ProjectileHitEvent(new DamageSpecifier(), target, tick.Owner);
        RaiseLocalEvent(tick.Owner, ref hit);

        if (!TryComp<EmbeddableProjectileComponent>(tick, out var embedded) || embedded.EmbeddedIntoUid != target)
        {
            ClearLatch(tick.Comp);
            return false;
        }

        // A bite lands from up to a tile away, and what is embedded stays where it was.
        _transform.SetLocalPosition(tick.Owner, FreeSpot(tick, target));
        tick.Comp.ProtectedFromRetirement = true;
        if (playSound)
            _audio.PlayPvs(BiteSound, tick.Owner, AudioParams.Default.WithMaxDistance(12f));
        _popup.PopupEntity(Loc.GetString("wg-flesh-tick-latched"), target, target, PopupType.MediumCaution);
        return true;
    }

    /// <summary>A place on the host that no other tick has, so that each can be seen and clicked.</summary>
    private Vector2 FreeSpot(Entity<WGFleshTickComponent> tick, EntityUid host)
    {
        var taken = new List<Vector2>();
        if (TryComp<EmbeddedContainerComponent>(host, out var container))
        {
            foreach (var other in container.EmbeddedObjects)
            {
                if (other != tick.Owner && HasComp<WGFleshTickComponent>(other))
                    taken.Add(Transform(other).LocalPosition);
            }
        }

        var spots = Math.Max(1, tick.Comp.MaxTicksPerHost);
        for (var i = 0; i < spots; i++)
        {
            var spot = Angle.FromDegrees(360f * i / spots).RotateVec(new Vector2(0f, tick.Comp.LatchedDistance));
            if (!taken.Exists(at => at.EqualsApprox(spot, 0.01f)))
                return spot;
        }

        return Vector2.Zero;
    }

    public bool Pulse(Entity<WGFleshTickComponent> tick)
    {
        if (tick.Comp.Host is not { } host || tick.Comp.TargetPart is not { } targetPart)
            return false;
        if (!TryComp<EmbeddableProjectileComponent>(tick, out var embedded) || embedded.EmbeddedIntoUid != host)
            return false;
        if (!IsAttachedHostValid(tick, host))
        {
            Detach(tick);
            return false;
        }

        var injection = new Solution(NaturalLetoferol, InjectionFor(tick.Comp, host));
        if (_bloodstream.TryAddToChemicals(host, injection))
            _reactive.DoEntityReaction(host, injection, ReactionMethod.Injection);

        _bloodstream.TryModifyBloodLevel(host, -tick.Comp.BloodDrain);

        var damage = new DamageSpecifier();
        damage.DamageDict["Piercing"] = tick.Comp.BruteDamage;
        _damageable.TryChangeDamage(host,
            damage,
            origin: tick.Owner,
            targetPart: targetPart,
            partMultiplier: 1f,
            canSever: false);
        return true;
    }

    /// <summary>What one pulse puts into the host: less once their blood carries a fair amount of letoferol already.</summary>
    private FixedPoint2 InjectionFor(WGFleshTickComponent tick, EntityUid host)
    {
        if (!_solutions.TryGetSolution(host, BloodstreamComponent.DefaultChemicalsSolutionName, out _, out var chemicals))
            return tick.InjectionAmount;

        var carried = chemicals.GetTotalPrototypeQuantity(Letoferol, NaturalLetoferol);
        return carried < tick.SaturatedAt ? tick.InjectionAmount : tick.InjectionAmount * tick.SaturatedInjection;
    }

    public bool RemoveFromHost(Entity<WGFleshTickComponent> tick, EntityUid host)
    {
        if (tick.Comp.Host != host)
            return false;
        if (!TryComp<EmbeddableProjectileComponent>(tick, out var embedded) || embedded.EmbeddedIntoUid != host)
            return false;

        Detach(tick);
        return true;
    }

    private void BeginLeap(Entity<WGFleshTickComponent> tick, EntityUid target)
    {
        tick.Comp.NextLeap = _timing.CurTime + TimeSpan.FromSeconds(tick.Comp.LeapCooldown);

        var origin = _transform.GetMapCoordinates(tick.Owner);
        var destination = _transform.GetMapCoordinates(target);
        if (origin.MapId != destination.MapId)
            return;

        var direction = destination.Position - origin.Position;
        if (direction.LengthSquared() < 0.09f)
        {
            TryLatch(tick, target);
            return;
        }

        tick.Comp.Leaping = true;
        _throwing.TryThrow(tick.Owner,
            direction,
            tick.Comp.LeapSpeed,
            tick.Owner,
            pushbackRatio: 0f,
            compensateFriction: false,
            recoil: false,
            animated: true,
            playSound: false,
            doSpin: false);

        if (!HasComp<ThrownItemComponent>(tick.Owner))
            tick.Comp.Leaping = false;
    }

    private EntityUid? FindLeapTarget(EntityUid tick, WGFleshTickComponent component)
    {
        EntityUid? nearest = null;
        var nearestDistance = float.MaxValue;
        var origin = _transform.GetMapCoordinates(tick);

        foreach (var candidate in _lookup.GetEntitiesInRange<MobStateComponent>(origin, component.LeapRange))
        {
            if (!CanLatch((tick, component), candidate.Owner))
                continue;
            if (!_interaction.InRangeUnobstructed(tick, candidate.Owner, component.LeapRange, popup: false))
                continue;

            var target = _transform.GetMapCoordinates(candidate.Owner);
            if (target.MapId != origin.MapId)
                continue;
            var distance = Vector2.DistanceSquared(origin.Position, target.Position);
            if (distance >= nearestDistance)
                continue;

            nearest = candidate.Owner;
            nearestDistance = distance;
        }
        return nearest;
    }

    private bool IsAttachedHostValid(Entity<WGFleshTickComponent> tick, EntityUid host)
    {
        return !TerminatingOrDeleted(host)
            && _mobState.IsAlive(host)
            && tick.Comp.TargetPart is { } part
            && HasBodyPart(host, part);
    }

    private bool TrySelectBodyPart(EntityUid host, out TargetBodyPart selected)
    {
        selected = default;
        var candidates = new List<TargetBodyPart>();
        foreach (var part in TargetParts)
        {
            if (HasBodyPart(host, part))
                candidates.Add(part);
        }

        if (candidates.Count == 0)
            return false;
        selected = candidates[_random.Next(candidates.Count)];
        return true;
    }

    private bool HasBodyPart(EntityUid host, TargetBodyPart target)
    {
        // As a hit lands: a custom body may have a limb in the middle, which is of both sides.
        return _targets.GetLimbs(host, target).Count > 0;
    }

    private void Detach(Entity<WGFleshTickComponent> tick)
    {
        tick.Comp.Leaping = false;
        tick.Comp.NextLeap = _timing.CurTime + TimeSpan.FromSeconds(tick.Comp.LeapCooldown);
        tick.Comp.ResumeBitingAt = tick.Comp.NextLeap;
        if (TryComp<EmbeddableProjectileComponent>(tick, out var embedded) && embedded.EmbeddedIntoUid != null)
            _projectiles.EmbedDetach(tick.Owner, embedded);
        if (!TerminatingOrDeleted(tick.Owner))
            _physics.SetBodyType(tick.Owner, BodyType.KinematicController);
        ClearLatch(tick.Comp);
    }

    private static void ClearLatch(WGFleshTickComponent component)
    {
        component.Host = null;
        component.TargetPart = null;
    }

    private void ProtectIfClaimed(EntityUid uid, WGFleshTickComponent component)
    {
        if (component.ProtectedFromRetirement)
            return;
        if (HasComp<ActorComponent>(uid)
            || TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind
            || _containers.IsEntityInContainer(uid))
        {
            component.ProtectedFromRetirement = true;
        }
    }

    private bool ShouldRetire(EntityUid uid, WGFleshTickComponent component, TimeSpan now)
    {
        if (component.ProtectedFromRetirement
            || now - component.SpawnedAt < TimeSpan.FromSeconds(component.RetirementTime))
            return false;

        var coordinates = _transform.GetMapCoordinates(uid);
        return !_lookup.GetEntitiesInRange<ActorComponent>(coordinates, component.RetirementPlayerRange).Any();
    }

    private void ScheduleHunt(WGFleshTickComponent component)
    {
        component.NextHuntSound = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(12f, 25f));
    }
}
