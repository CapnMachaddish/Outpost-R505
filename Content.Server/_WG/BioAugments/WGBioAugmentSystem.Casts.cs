using System.Numerics;
using Content.Shared._WG.RMCCore.Tether;
using Content.Shared.Projectiles;
using Content.Shared.Stunnable;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._WG.BioAugments;
using Content.Shared.Actions;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Throwing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Spawners;

namespace Content.Server._WG.BioAugments;

/// <summary>A stationary acid pool or a scald that travels with its victim.</summary>
[RegisterComponent]
public sealed partial class WGBioSecretionComponent : Component
{
    public EntityUid Source;
    public int Damage;
    public int Pulses;
    public bool Pool;
    public EntityUid? Splatter;
    public TimeSpan NextPulse;
}

public sealed partial class WGBioAugmentSystem
{
    [Dependency] private BloodstreamSystem _blood = default!;
    [Dependency] private GunSystem _gun = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private WGBioSwarmSystem _swarm = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    private const string Spines = "WGSpineGlands";
    private const string Tendril = "WGAbductingTendril";

    /// <summary>Charge only after the action system validates access and the mutation accepts the target.</summary>
    private bool Spend(Entity<WGBioHostComponent> ent, BaseActionEvent args, float doses, string power, Func<bool>? apply = null)
    {
        var state = ent.Comp.Reserve;
        var cost = (int) (doses * WGBioReserve.Units);
        if (state.Fuel < cost)
        {
            _popup.PopupEntity(Loc.GetString("wg-bio-insufficient"), ent, ent);
            return false;
        }

        if (apply != null && !apply())
            return false;

        args.Handled = true;
        var before = state.Fuel;
        state.Fuel -= cost;
        WarnDepletion(ent, before, state.Fuel);
        Refresh(ent, ent.Comp);
        ShowCast(ent, power);
        _audio.PlayPvs(new SoundPathSpecifier($"/Audio/_WG/BioAugments/{power.ToLowerInvariant()}.ogg"), ent);
        return true;
    }

    private void OnSpines(Entity<WGBioHostComponent> ent, ref WGBioSpinesEvent args)
    {
        var stage = ActiveStage(ent, Spines);
        if (args.Handled || stage == 0)
            return;

        if (_swarm.Covered(ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-bio-shrouded"), ent, ent);
            return;
        }

        var origin = _transform.GetMapCoordinates(ent);
        var offset = _transform.ToMapCoordinates(args.Target).Position - origin.Position;
        var range = 3 + 2 * stage;
        if (offset.LengthSquared() < 0.01f || offset.LengthSquared() > range * range ||
            !Spend(ent, args, stage * 0.5f, "Spines"))
            return;

        const float speed = 18f;
        for (var i = 0; i < 2; i++)
        {
            var barb = Spawn("WGBioBarb", origin);
            Comp<TimedDespawnComponent>(barb).Lifetime = range / speed;
            Comp<ProjectileComponent>(barb).Damage.DamageDict["Piercing"] = FixedPoint2.New(17.5f + 2.5f * stage);
            var angle = Angle.FromDegrees(i == 0 ? -1 : 1);
            _gun.ShootProjectile(barb, angle.RotateVec(offset), default, ent, ent, speed);
        }
    }

    private void OnTendril(Entity<WGBioHostComponent> ent, ref WGBioTendrilEvent args)
    {
        var target = args.Target;
        var stage = ActiveStage(ent, Tendril);
        if (args.Handled || stage == 0 || target == ent.Owner || !HasComp<MobStateComponent>(target) ||
            _mobs.IsDead(target) || Transform(target).Anchored || HasComp<ThrownItemComponent>(target) ||
            CompOrNull<BuckleComponent>(target) is { Buckled: true })
            return;

        var offset = _transform.GetWorldPosition(ent) - _transform.GetWorldPosition(target);
        var distance = offset.Length();
        if (distance <= 1f || distance > 2 + 2 * stage || !Spend(ent, args, 2, "Tendril"))
            return;

        var hook = SpawnAttachedTo("WGBioTether", new EntityCoordinates(target, Vector2.Zero));
        var tether = Comp<RMCTetherComponent>(hook);
        tether.TetherOrigin = ent.Owner;
        Dirty(hook, tether);
        _stun.TryKnockdown(target, TimeSpan.FromSeconds(0.5 + 0.5 * stage), true);
        _throwing.TryThrow(target, offset * ((distance - 0.8f) / distance), 12f, ent, pushbackRatio: 0f,
            compensateFriction: true, recoil: false, animated: false, playSound: false, doSpin: false);
    }

    private void OnTransfusion(Entity<WGBioHostComponent> ent, ref WGBioTransfusionEvent args)
    {
        var target = args.Target;
        var stage = ActiveStage(ent, "WGSymbioticTransfusion");
        if (args.Handled || stage == 0)
            return;

        if (target == ent.Owner || !TryComp<BloodstreamComponent>(target, out var blood) ||
            !HasComp<MobStateComponent>(target) || _mobs.IsDead(target) || !HasComp<DamageableComponent>(target))
        {
            _popup.PopupEntity(Loc.GetString("wg-bio-transfusion-invalid"), ent, ent);
            return;
        }

        if (!Spend(ent, args, 3, "Transfusion", () => Transfuse(ent, target, blood, stage)))
            return;

        _popup.PopupEntity(Loc.GetString("wg-bio-transfusion-sent", ("patient", target)), ent, ent);
        _popup.PopupEntity(Loc.GetString("wg-bio-transfusion-received"), target, target);
    }

    /// <summary>Treat open wounds independently of part damage and replenish the patient's own blood type.</summary>
    private bool Transfuse(EntityUid user, EntityUid target, BloodstreamComponent blood, int stage)
    {
        var budget = FixedPoint2.New(6 + 6 * stage);
        var heal = new DamageSpecifier();
        var treated = false;
        foreach (var type in Physical)
        {
            heal.DamageDict[type] = -budget;
            treated |= _stasis.CloseWounds(target, type, budget) < budget;
        }

        if (HasComp<WoundHostComponent>(target))
            treated |= _routing.TryApplyDamage(target, heal, origin: user, ignoreResistances: true, healWounds: false);
        else
            treated |= _damage.TryChangeDamage(target, heal, ignoreResistances: true, origin: user) is { Empty: false };

        if (_solutions.ResolveSolution(target, blood.BloodSolutionName, ref blood.BloodSolution, out var solution)
            && solution.AvailableVolume > 0)
            treated |= _blood.TryModifyBloodLevel(target, FixedPoint2.Min(solution.AvailableVolume, 15 * stage), blood);

        if (!treated)
            _popup.PopupEntity(Loc.GetString("wg-bio-transfusion-healthy"), user, user);
        return treated;
    }

    private void OnShroud(Entity<WGBioHostComponent> ent, ref WGBioShroudEvent args)
    {
        var stage = ActiveStage(ent, "WGAmberShroud");
        if (args.Handled || stage == 0 || !Spend(ent, args, 4, "Shroud"))
            return;

        var cloud = Spawn("WGBioShroud", _transform.ToMapCoordinates(args.Target));
        Comp<TimedDespawnComponent>(cloud).Lifetime = 3 + 3 * stage;
    }

    private void OnAcid(Entity<WGBioHostComponent> ent, ref WGBioAcidEvent args)
    {
        var stage = ActiveStage(ent, "WGCorrosiveSecretion");
        if (args.Handled || stage == 0 || !Spend(ent, args, 2, "Acid"))
            return;

        var pool = Spawn("WGBioPool", _transform.ToMapCoordinates(args.Target));
        var acid = AddComp<WGBioSecretionComponent>(pool);
        acid.Source = ent;
        acid.Pool = true;
        acid.Damage = 1 + stage;
        acid.Pulses = 16;
        acid.NextPulse = _time.CurTime;
    }

    private void OnBoil(Entity<WGBioHostComponent> ent, ref WGBioBoilEvent args)
    {
        var stage = ActiveStage(ent, "WGBloodBoil");
        if (args.Handled || stage == 0 || !Spend(ent, args, 4, "Boil"))
            return;

        var center = _transform.ToMapCoordinates(args.Target);
        foreach (var target in Exposed(center, 2f))
        {
            if (target == ent.Owner || !HasComp<BloodstreamComponent>(target))
                continue;

            var scald = EnsureComp<WGBioSecretionComponent>(target);
            if (scald.Pulses > 0 && scald.Damage > 2 + stage)
                continue;

            if (!Exists(scald.Splatter))
                scald.Splatter = SpawnAttachedTo("WGBioScald", new EntityCoordinates(target, Vector2.Zero));

            scald.Source = ent;
            scald.Damage = 2 + stage;
            if (scald.Pulses == 0)
                scald.NextPulse = _time.CurTime + TimeSpan.FromSeconds(1);
            scald.Pulses = 6;
            _popup.PopupEntity(Loc.GetString("wg-bio-boiling"), target, target);
        }
    }

    /// <summary>The same splatter stays attached across refreshes until the last pulse.</summary>
    private void OnSecretionShutdown(Entity<WGBioSecretionComponent> ent, ref ComponentShutdown args)
    {
        QueueDel(ent.Comp.Splatter);
    }

    /// <summary>Exclude dead creatures and bodies behind walls from both splash effects.</summary>
    private IEnumerable<EntityUid> Exposed(MapCoordinates center, float range)
    {
        foreach (var target in _lookup.GetEntitiesInRange<MobStateComponent>(center, range))
        {
            if (!_mobs.IsDead(target.Owner) && _interaction.InRangeUnobstructed(center, target.Owner, range))
                yield return target.Owner;
        }
    }

    /// <summary>Acid checks occupancy four times a second. Blood boil stays on one victim.</summary>
    private void UpdateSecretions(TimeSpan now)
    {
        var query = EntityQueryEnumerator<WGBioSecretionComponent>();
        while (query.MoveNext(out var uid, out var effect))
        {
            if (effect.Pulses == 0 || effect.NextPulse > now)
                continue;

            effect.NextPulse += TimeSpan.FromSeconds(effect.Pool ? 0.25 : 1);
            var damage = new DamageSpecifier();
            damage.DamageDict[effect.Pool ? "Caustic" : "Heat"] = FixedPoint2.New(effect.Damage);
            EntityUid? source = Exists(effect.Source) ? effect.Source : null;
            if (effect.Pool)
            {
                foreach (var target in Exposed(_transform.GetMapCoordinates(uid), 1.5f))
                {
                    _damage.TryChangeDamage(target, damage, origin: source);
                    // Refresh only the duration. Extra multipliers would stack on every pulse.
                    _stun.TrySlowdown(target, TimeSpan.FromSeconds(0.35), true);
                }
            }
            else if (!_mobs.IsDead(uid))
                _damage.TryChangeDamage(uid, damage, origin: source);

            if (--effect.Pulses == 0)
                RemCompDeferred<WGBioSecretionComponent>(uid);
        }
    }
}
