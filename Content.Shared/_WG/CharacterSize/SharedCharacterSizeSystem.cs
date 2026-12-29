using Content.Shared._CE.ZLevels.Damage;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.RMCCore.Vents;
using Content.Shared.Buckle.Components;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.Components;
using Robust.Shared.Audio;
using Robust.Shared.Configuration;
using Robust.Shared.Physics.Components;

namespace Content.Shared._WG.CharacterSize;

/// <summary>Applies cached measurements to movement, handling and clearance on both sides.</summary>
public sealed partial class SharedCharacterSizeSystem : EntitySystem
{
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private BodyRigShapeSystem _shape = default!;
    [Dependency] private ModSuitSystem _suits = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Whether to apply size-dependent movement modifiers.</summary>
    public bool MovementEnabled => _cfg.GetCVar(CharacterSizeCVars.Movement);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BodyRigShapeComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
        SubscribeLocalEvent<WGShoulderRideComponent, RefreshMovementSpeedModifiersEvent>(OnRideSpeed);
        SubscribeLocalEvent<BodyRigShapeComponent, RefreshFrictionModifiersEvent>(OnFriction);
        SubscribeLocalEvent<BodyRigShapeComponent, RefreshWeightlessModifiersEvent>(OnWeightless);
        Subs.CVar(_cfg, CharacterSizeCVars.Movement, RefreshMotion);
        Subs.CVar(_cfg, CharacterSizeCVars.Handling, RefreshPullers);
        SubscribeLocalEvent<BodyRigShapeComponent, VentEnterAttemptEvent>(OnVent);
        SubscribeLocalEvent<BodyRigShapeComponent, CEZFallingDamageCalculateEvent>(OnFall);
        SubscribeLocalEvent<WGShoulderRideComponent, VentEnterAttemptEvent>(OnRideVent);
        SubscribeLocalEvent<WGShoulderRideComponent, BuckleAttemptEvent>(OnCarrierBuckle);
    }

    private void RefreshMotion(bool enabled)
    {
        var query = AllEntityQuery<BodyRigShapeComponent, MovementSpeedModifierComponent>();
        while (query.MoveNext(out var uid, out _, out var speed))
            _movement.RefreshMovementSpeedModifiers(uid, speed, alsoFriction: true);
    }

    private void RefreshPullers(bool enabled)
    {
        var query = AllEntityQuery<PullerComponent, MovementSpeedModifierComponent>();
        while (query.MoveNext(out var uid, out var puller, out var speed))
        {
            if (puller.Pulling != null)
                _movement.RefreshMovementSpeedModifiers(uid, speed);
        }
    }

    private static void OnRideSpeed(EntityUid uid, WGShoulderRideComponent component, RefreshMovementSpeedModifiersEvent args)
    {
        args.ModifySpeed(0.85f);
    }

    /// <summary>
    /// A large body keeps its pace while fed and watered, but slows down sooner and harder as it goes hungry or thirsty.
    /// </summary>
    private void OnSpeed(EntityUid uid, BodyRigShapeComponent component, RefreshMovementSpeedModifiersEvent args)
    {
        if (!MovementEnabled || component.Metrics.Growth <= 0f)
            return;

        var (hunger, thirst) = Appetite(uid);
        var speed = (hunger > 0 ? component.Metrics.HungerSpeed(hunger > 1) : 1f)
            * (thirst > 0 ? component.Metrics.HungerSpeed(thirst > 1) : 1f);
        if (speed < 1f)
            args.ModifySpeed(speed);
    }

    /// <summary>Melee reach to a species-sized body's, under the handling setting.</summary>
    public float Reach(EntityUid uid)
    {
        return _cfg.GetCVar(CharacterSizeCVars.Handling) ? _shape.Metrics(uid).Reach : 1f;
    }

    /// <summary>How hungry and how thirsty a body is: 0 fed, 1 peckish or thirsty, 2 starving or parched.</summary>
    public (int Hunger, int Thirst) Appetite(EntityUid uid)
    {
        var hunger = CompOrNull<HungerComponent>(uid)?.CurrentThreshold switch
        {
            HungerThreshold.Peckish => 1,
            HungerThreshold.Starving or HungerThreshold.Dead => 2,
            _ => 0,
        };
        var thirst = CompOrNull<ThirstComponent>(uid)?.CurrentThirstThreshold switch
        {
            ThirstThreshold.Thirsty => 1,
            ThirstThreshold.Parched or ThirstThreshold.Dead => 2,
            _ => 0,
        };
        return (hunger, thirst);
    }

    private void OnFriction(Entity<BodyRigShapeComponent> ent, ref RefreshFrictionModifiersEvent args)
    {
        var agility = Motion(ent, ent.Comp.Metrics).Agility;
        args.ModifyFriction(agility);
        args.ModifyAcceleration(agility);
    }

    private void OnWeightless(Entity<BodyRigShapeComponent> ent, ref RefreshWeightlessModifiersEvent args)
    {
        var agility = Motion(ent, ent.Comp.Metrics).Agility;
        args.WeightlessAcceleration *= agility;
        args.WeightlessFriction *= agility;
        args.WeightlessFrictionNoInput *= agility;
    }

    private void OnFall(EntityUid uid, BodyRigShapeComponent shape, CEZFallingDamageCalculateEvent args)
    {
        // CE also raises this event on anyone underneath the falling entity.
        if (args.Fallen == uid && MovementEnabled)
            args.DamageMultiplier *= shape.Metrics.FallImpact;
    }

    /// <summary>Scale a successful slip once, after footwear and surface checks.</summary>
    public float SlipMomentum(EntityUid uid) => MovementEnabled ? _shape.Metrics(uid).SlipMomentum : 1f;

    /// <summary>Only repositioning cargo uses leverage. Moving a person uses the existing mass contest.</summary>
    public float ObjectPush(EntityUid user, EntityUid target)
    {
        return _cfg.GetCVar(CharacterSizeCVars.Handling) && !HasComp<MobStateComponent>(target)
            ? _shape.Metrics(user).ObjectPush
            : 1f;
    }

    private void OnVent(EntityUid uid, BodyRigShapeComponent component, VentEnterAttemptEvent args)
    {
        if (_cfg.GetCVar(CharacterSizeCVars.Clearance) && !component.Metrics.FitsVent)
            args.Cancel();
    }

    /// <summary>Powered suits compensate for movement penalties without changing physical mass or clearance.</summary>
    public CharacterSizeMetrics Motion(EntityUid uid) => Motion(uid, _shape.Metrics(uid));

    private CharacterSizeMetrics Motion(EntityUid uid, CharacterSizeMetrics metrics)
    {
        return !MovementEnabled || metrics.Effort > 1f && _suits.SupportsLoad(uid)
            ? CharacterSizeMetrics.Standard
            : metrics;
    }

    /// <summary>Keep footwear, terrain and stealth modifiers when adjusting a step.</summary>
    public AudioParams Footstep(EntityUid uid, AudioParams audio)
    {
        var amplitude = MovementEnabled ? _shape.Metrics(uid).Footfall : 1f;
        if (amplitude == 1f)
            return audio;

        return audio.WithVolume(audio.Volume + 20f * MathF.Log10(amplitude))
            .WithPitchScale(audio.Pitch * (1f - (amplitude - 1f) * 0.25f))
            .WithMaxDistance(audio.MaxDistance * MathF.Sqrt(amplitude));
    }

    /// <summary>
    /// Relative load, limited so even the heaviest patient can still be dragged. Bodies compare by size within their
    /// species, so a light species is not slowed again for its species weight; anything without a body counts as
    /// ordinary.
    /// </summary>
    public float LoadRatio(EntityUid carrier, EntityUid load)
    {
        if (!_cfg.GetCVar(CharacterSizeCVars.Handling))
            return 1f;

        // Real weight, kept for the species balance pass: it would make light species drag, carry and break grabs
        // slower on top of the upstream carry limits.
        // if (!TryComp<PhysicsComponent>(carrier, out var actor) || actor.Mass <= 0f
        //     || !TryComp<PhysicsComponent>(load, out var cargo) || cargo.Mass <= 0f)
        //     return 1f;
        // var ratio = cargo.Mass / actor.Mass;
        var ratio = _shape.Metrics(load).Bodyweight / _shape.Metrics(carrier).Bodyweight;
        if (ratio > 1f && _suits.SupportsLoad(carrier))
            ratio = Math.Max(1f, ratio * 0.5f);
        return Math.Clamp(ratio, 0.5f, 3f);
    }

    /// <summary>Adjust the existing slowdown, never granting a speed boost for dragging something.</summary>
    public (float Walk, float Sprint) Drag(EntityUid carrier, EntityUid load, float walk, float sprint)
    {
        if (!_cfg.GetCVar(CharacterSizeCVars.Handling)
            || !HasComp<BodyRigShapeComponent>(carrier) && !HasComp<BodyRigShapeComponent>(load))
            return (walk, sprint);

        // Patients compare by size, and a dense one is harder to drag. Cargo already encodes its burden in the held
        // speed modifier.
        var ratio = HasComp<HumanoidAppearanceComponent>(load)
            ? LoadRatio(carrier, load) * _shape.Metrics(load).Density
            : _shape.Metrics(carrier).Haul;
        return (Adjusted(walk), Adjusted(sprint));

        float Adjusted(float modifier)
        {
            if (modifier <= 0f || modifier >= 1f)
                return modifier;

            var penalty = (1f - modifier) * ratio;
            return Math.Clamp(1f - penalty, Math.Min(0.25f, modifier), 1f);
        }
    }
}
