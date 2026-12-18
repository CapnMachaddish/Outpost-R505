using System.Numerics;
using Content.Server.NPC.Components;
using Content.Server.NPC.Events;
using Content.Server.NPC.Systems;
using Content.Server.Weapons.Melee;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.Interaction;
using Content.Shared.Movement.Components;
using Content.Shared.NPC;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Physics.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>Steers a melee mob around its target between swings and leads a moving target it can't reach.</summary>
public sealed partial class MeleeFootworkSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MeleeWeaponSystem _melee = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGMeleeCombatSystem _combat = default!;

    private const float MovingSpeed = 0.5f;
    private const float MinLead = 0.1f;
    private const float RadiusPull = 2f;
    private static readonly TimeSpan FlankGap = TimeSpan.FromSeconds(0.25);

    private readonly HashSet<Entity<NPCMeleeCombatComponent>> _attackers = new();

    /// <summary>Mobs whose footwork ended with their facing held, and when the hold comes off.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _lingering = new();
    private readonly List<EntityUid> _released = new();

    private EntityQuery<NPCMeleeCombatComponent> _meleeQuery;
    private EntityQuery<PhysicsComponent> _physicsQuery;
    private EntityQuery<WGMeleeCombatantComponent> _combatantQuery;
    private EntityQuery<MobSensesComponent> _sensesQuery;

    public override void Initialize()
    {
        base.Initialize();
        _meleeQuery = GetEntityQuery<NPCMeleeCombatComponent>();
        _physicsQuery = GetEntityQuery<PhysicsComponent>();
        _combatantQuery = GetEntityQuery<WGMeleeCombatantComponent>();
        _sensesQuery = GetEntityQuery<MobSensesComponent>();

        SubscribeLocalEvent<NPCMeleeCombatComponent, NPCSteeringEvent>(OnMeleeArrival);
        SubscribeLocalEvent<ActiveMeleeFootworkComponent, NPCSteeringEvent>(OnSteering);
        SubscribeLocalEvent<ActiveMeleeFootworkComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnShutdown(Entity<ActiveMeleeFootworkComponent> ent, ref ComponentShutdown args)
    {
        if (!ent.Comp.HeldFacing)
            return;

        if (TryComp<MobMeleeFootworkComponent>(ent, out var config) && config.FaceLinger > TimeSpan.Zero)
            _lingering[ent] = _timing.CurTime + config.FaceLinger;
        else
            RemCompDeferred<NoRotateOnMoveComponent>(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_lingering.Count == 0)
            return;

        var now = _timing.CurTime;
        _released.Clear();
        foreach (var (uid, until) in _lingering)
        {
            if (now >= until)
                _released.Add(uid);
        }

        foreach (var uid in _released)
        {
            _lingering.Remove(uid);
            if (!TerminatingOrDeleted(uid))
                RemCompDeferred<NoRotateOnMoveComponent>(uid);
        }
    }

    /// <summary>
    /// Keeps a mob near its target looking at it, whichever way it walks. Farther out it turns with its steps again.
    /// </summary>
    private void Face(Entity<ActiveMeleeFootworkComponent> ent, MobMeleeFootworkComponent config, Vector2 toTarget,
        float distance)
    {
        var hold = config.FaceTarget && distance <= config.FaceRange;
        if (hold != ent.Comp.HeldFacing)
        {
            // The hold left on by its last footwork is taken over as it is.
            var kept = hold && _lingering.Remove(ent);

            // A mob that already has the component, such as one a player set up, keeps it.
            if (hold && !kept && HasComp<NoRotateOnMoveComponent>(ent))
                return;

            ent.Comp.HeldFacing = hold;
            if (hold && !kept)
                AddComp<NoRotateOnMoveComponent>(ent);
            else if (!hold)
                RemCompDeferred<NoRotateOnMoveComponent>(ent);
        }

        if (hold)
            _ai.Face(ent, toTarget.ToWorldAngle());
    }

    /// <summary>Stops a direct melee approach at its target without disturbing deliberate footwork.</summary>
    private void OnMeleeArrival(Entity<NPCMeleeCombatComponent> ent, ref NPCSteeringEvent args)
    {
        var steering = args.Steering;
        var target = ent.Comp.Target;
        if (steering.Coordinates.EntityId != target || steering.Coordinates.Position != Vector2.Zero
            || !TryComp<NumobComponent>(ent, out var ai) || !ai.Live
            || HasComp<ActiveMeleeFootworkComponent>(ent) || HasComp<NPCJukeComponent>(ent)
            || !TryComp<TransformComponent>(target, out var xform) || xform.MapID != args.Transform.MapID)
            return;

        var offset = _transform.GetWorldPosition(xform) - args.WorldPosition;
        var distanceSquared = offset.LengthSquared();
        if (distanceSquared > steering.Range * steering.Range)
            return;

        // Seek stops adding interest in range, but its previous directions still blend into sidesteps.
        Array.Clear(steering.Interest);
        if (distanceSquared > 0.01f)
            _ai.Face(ent, offset.ToWorldAngle(), args.Transform);
    }

    /// <summary>Makes the mob back away from its target to the range until the time.</summary>
    public void GiveGround(Entity<MobMeleeFootworkComponent?> ent, float range, TimeSpan until)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        ent.Comp.GiveGroundRange = range;
        if (until > ent.Comp.GiveGroundUntil)
            ent.Comp.GiveGroundUntil = until;
    }

    /// <summary>
    /// Moves the mob by its style: backing off, closing for its own heavy attack, circling or lunging.
    /// </summary>
    private void OnSteering(Entity<ActiveMeleeFootworkComponent> ent, ref NPCSteeringEvent args)
    {
        if (!TryComp<MobMeleeFootworkComponent>(ent, out var config) ||
            !_melee.TryGetWeapon(ent, out var weaponUid, out var weapon))
            return;

        // The melee task comes and goes between swings, so the hostile stands in for its target.
        var target = _meleeQuery.TryGetComponent(ent, out var melee)
            ? melee.Target
            : _sensesQuery.TryGetComponent(ent, out var senses) ? senses.Hostile ?? default : default;
        if (!TryComp<TransformComponent>(target, out var targetXform))
            return;

        var now = _timing.CurTime;
        var toTarget = _transform.GetWorldPosition(targetXform) - args.WorldPosition;
        var distance = toTarget.Length();
        if (distance == 0f)
        {
            // On the target's own spot, such as after a latch, no direction leads away, so it backs off the way
            // it faces.
            Steer(-_transform.GetWorldRotation(ent).ToWorldVec(), ref args);
            args.Steering.CanSeek = false;
            return;
        }

        var radial = toTarget / distance;
        _combatantQuery.TryGetComponent(target, out var foe);
        Face(ent, config, toTarget, distance);

        // A mob that cannot move seeks nothing. The seek would find no way and end its melee after every swing.
        if (!_ai.CanWalk(ent))
        {
            args.Steering.CanSeek = false;
            return;
        }

        if (config.Style == MobFootworkStyle.Press || config.StandAgainstPassive && IsPassive(ent, target, foe))
        {
            // In reach it stands its ground, and eases back when it has ended up on top of the target. Out of reach
            // the task's own steering walks it in.
            if (distance <= weapon.Range * config.HoldFraction)
            {
                if (distance < weapon.Range * config.CrowdFraction)
                    Steer(-radial, ref args);

                args.Steering.CanSeek = false;
            }

            return;
        }

        if (config.Style == MobFootworkStyle.Lunge)
            UpdateLunge(ent, config, weapon, target, foe, now);

        if (now < config.GiveGroundUntil)
        {
            if (distance < config.GiveGroundRange)
                Steer(-radial, ref args);

            args.Steering.CanSeek = false;
            return;
        }

        if (config.Style == MobFootworkStyle.Lunge)
        {
            // Past the wait it darts in on the task's own steering.
            if (now >= config.NextLunge)
                return;

            Flip(ent, config, now, target, targetXform, -radial);
            Circle(ent, radial, distance, weapon.Range, config.Standoff, config.Standoff, ref args);
            return;
        }

        if (_combatantQuery.TryGetComponent(ent, out var own) && own.WindupWeapon != null)
        {
            if (distance > _combat.SwingRange(ent, weaponUid, weapon.Range) * config.WindupFraction)
                Steer(radial, ref args);

            args.Steering.CanSeek = false;
            return;
        }

        if (distance > weapon.Range)
        {
            Lead(config, target, toTarget, ref args);
            return;
        }

        if (weapon.NextAttack <= now)
            return;

        if (_physicsQuery.TryGetComponent(target, out var targetPhysics) &&
            Vector2.Dot(targetPhysics.LinearVelocity, toTarget) > 0f)
            return;

        // A mob that sees a gun in its target's hands stays on top of it and does not circle out of reach.
        var pressure = foe != null && (foe.Guarding || _combat.IsExposed(target))
            || _sensesQuery.TryGetComponent(ent, out var seen)
            && seen.ReadsWeapons
            && seen.Hostile == target
            && seen.HostileWeapon == MobThreatWeapon.Gun;
        if (!pressure)
            Flip(ent, config, now, target, targetXform, -radial);

        Circle(ent, radial, distance, weapon.Range, pressure ? config.PressureFraction : config.HoldFraction,
            config.CrowdFraction, ref args);
    }

    /// <summary>
    /// Whether the mob's hostile stands still and winds up no attack. A mob that can tell what it holds also needs
    /// it to hold no weapon.
    /// </summary>
    private bool IsPassive(EntityUid uid, EntityUid target, WGMeleeCombatantComponent? foe)
    {
        return foe?.WindupWeapon == null
            && _sensesQuery.TryGetComponent(uid, out var senses)
            && senses.Hostile == target
            && (!senses.ReadsWeapons || senses.HostileWeapon == MobThreatWeapon.None)
            && (!_physicsQuery.TryGetComponent(target, out var physics)
                || physics.LinearVelocity.LengthSquared() < MovingSpeed * MovingSpeed);
    }

    /// <summary>Starts a pull back when the mob has just attacked, or when it flinches from a heavy attack.</summary>
    private void UpdateLunge(EntityUid uid,
        MobMeleeFootworkComponent config,
        MeleeWeaponComponent weapon,
        EntityUid target,
        WGMeleeCombatantComponent? foe,
        TimeSpan now)
    {
        var standoff = weapon.Range * config.Standoff;
        if (weapon.NextAttack != config.SeenAttack)
        {
            config.SeenAttack = weapon.NextAttack;
            if (weapon.NextAttack > now)
            {
                config.GiveGroundRange = standoff;
                config.GiveGroundUntil = now + TimeSpan.FromSeconds(config.RetreatTime);
                config.NextLunge = config.GiveGroundUntil
                    + TimeSpan.FromSeconds(_random.NextFloat(config.LungeMin, config.LungeMax));
                _ai.TallyMelee(uid, MobMeleeStat.Darts);
            }
        }

        if (foe?.WindupWeapon is not { } winding
            || foe.WindupStart == config.SeenWindup
            || !_combat.Committed(target, foe, winding))
            return;

        config.SeenWindup = foe.WindupStart;
        if (!_random.Prob(config.FlinchChance))
            return;

        _ai.TallyMelee(uid, MobMeleeStat.Flinches);
        config.GiveGroundRange = standoff;
        if (foe.WindupEnd > config.GiveGroundUntil)
            config.GiveGroundUntil = foe.WindupEnd;
    }

    /// <summary>Picks the side the mob circles when its time on the current side is up.</summary>
    private void Flip(Entity<ActiveMeleeFootworkComponent> ent,
        MobMeleeFootworkComponent config,
        TimeSpan now,
        EntityUid target,
        TransformComponent targetXform,
        Vector2 fromTarget)
    {
        // A flanker follows the other attacker's place, not the flip timer, or the two cross and never stay opposite.
        if (config.FlankAllies && now >= ent.Comp.NextFlank)
        {
            ent.Comp.NextFlank = now + FlankGap;
            ent.Comp.Flank = FlankSide(ent, config, target, targetXform, fromTarget, ent.Comp.Flank == 0f);
        }

        if (ent.Comp.Flank is { } flank)
        {
            ent.Comp.Side = flank;
            return;
        }

        if (now < ent.Comp.NextFlip && ent.Comp.Side != 0f)
            return;

        ent.Comp.Side = _random.Prob(0.5f) ? 1f : -1f;
        var span = (config.FlipMax - config.FlipMin).TotalSeconds;
        ent.Comp.NextFlip = now + config.FlipMin + TimeSpan.FromSeconds(_random.NextDouble() * span);
    }

    /// <summary>
    /// The side that takes the mob away from the nearest other attacker of its target, 0 when the two already stand
    /// on opposite sides, or null when there is none.
    /// </summary>
    private float? FlankSide(EntityUid uid,
        MobMeleeFootworkComponent config,
        EntityUid target,
        TransformComponent targetXform,
        Vector2 fromTarget,
        bool holding)
    {
        if (!config.FlankAllies || config.Style != MobFootworkStyle.Circle)
            return null;

        var centre = _transform.GetMapCoordinates(target, targetXform);
        _attackers.Clear();
        _lookup.GetEntitiesInRange(centre, config.FlankRange, _attackers);
        Vector2? nearest = null;
        var best = float.MaxValue;
        foreach (var other in _attackers)
        {
            if (other.Owner == uid || other.Comp.Target != target)
                continue;

            var offset = _transform.GetWorldPosition(other) - centre.Position;
            var length = offset.LengthSquared();
            if (length >= best || length == 0f)
                continue;

            best = length;
            nearest = offset;
        }

        if (nearest is not { } ally)
            return null;

        ally = Vector2.Normalize(ally);
        if (Vector2.Dot(ally, fromTarget) < (holding ? config.OppositeKeepDot : config.OppositeDot))
            return 0f;

        // Side 1 circles clockwise. A mob that stands counter-clockwise of the other attacker keeps going that way.
        return ally.X * fromTarget.Y - ally.Y * fromTarget.X > 0f ? -1f : 1f;
    }

    /// <summary>
    /// Steers round the target at a share of the weapon's range. A mob closer than that only eases back out once
    /// it is inside <paramref name="crowd"/>, so a circling mob does not step out after every swing.
    /// </summary>
    private void Circle(Entity<ActiveMeleeFootworkComponent> ent,
        Vector2 radial,
        float distance,
        float range,
        float hold,
        float crowd,
        ref NPCSteeringEvent args)
    {
        var tangent = new Vector2(-radial.Y, radial.X) * ent.Comp.Side;
        var correction = (distance - range * hold) / range;
        if (correction < 0f)
            correction = MathF.Min((distance - range * MathF.Min(crowd, hold)) / range, 0f);

        var direction = tangent + radial * correction * RadiusPull;
        // A mob holding its place at the right distance has nowhere to steer.
        if (direction.LengthSquared() > 0.0001f)
            Steer(Vector2.Normalize(direction), ref args);

        args.Steering.CanSeek = false;
    }

    /// <summary>Adds a world direction to the steering's interest.</summary>
    private static void Steer(Vector2 direction, ref NPCSteeringEvent args)
    {
        var dir = args.OffsetRotation.RotateVec(direction);
        for (var i = 0; i < SharedNPCSteeringSystem.InterestDirections; i++)
        {
            var result = Vector2.Dot(dir, NPCSteeringSystem.Directions[i]);
            if (result > 0f)
                args.Steering.Interest[i] = MathF.Max(args.Steering.Interest[i], result);
        }
    }

    /// <summary>Steers at where a moving target will be after the lead time.</summary>
    private void Lead(MobMeleeFootworkComponent config, EntityUid target, Vector2 toTarget, ref NPCSteeringEvent args)
    {
        if (config.LeadTime <= 0f
            || !_physicsQuery.TryGetComponent(target, out var physics)
            || physics.LinearVelocity.LengthSquared() < MovingSpeed * MovingSpeed)
            return;

        var lead = toTarget + physics.LinearVelocity * config.LeadTime;
        if (lead.LengthSquared() >= MinLead * MinLead)
            Steer(Vector2.Normalize(lead), ref args);
    }
}
