using Content.Shared._WG.RMCCore.Armor;
using Content.Shared._WG.RMCCore.Explosion;
using Content.Shared._WG.RMCCore.Projectiles;
using Content.Shared._WG.Xenonids.Acid;
using Content.Shared._WG.Xenonids.Leap;
using Content.Shared._WG.Xenonids.Plasma;
using Content.Shared._WG.Xenonids.Projectile.Spit.Charge;
using Content.Shared._WG.Xenonids.Projectile.Spit.Standard;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Projectiles;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Xenonids.Projectile.Spit;

/// <summary>Pressure, stored acid and paratoxin for the Spitter evolution line.</summary>
public sealed partial class XenoSpitSystem
{
    [Dependency] private RMCProjectileSystem _acidProjectiles = default!;
    [Dependency] private SharedXenoAcidSystem _acid = default!;
    [Dependency] private XenoPlasmaSystem _acidPlasma = default!;
    [Dependency] private EntityLookupSystem _acidLookup = default!;
    [Dependency] private SharedInteractionSystem _acidInteraction = default!;

    private void InitializeAcidCastes()
    {
        SubscribeLocalEvent<WGDissolverComponent, WGStoreAcidEvent>(OnStore);
        SubscribeLocalEvent<WGDissolverComponent, CMGetArmorEvent>(OnStoredArmor);
        SubscribeLocalEvent<WGDissolverComponent, WGCorrosiveSpitEvent>(OnJet);
        SubscribeLocalEvent<WGDissolverComponent, WGAcidBlobEvent>(OnBlob);
        SubscribeLocalEvent<WGDissolverComponent, WGEnzymaticBreathEvent>(OnBreath);
        SubscribeLocalEvent<WGDespoilerComponent, DamageChangedEvent>(OnWound);
        SubscribeLocalEvent<WGDespoilerComponent, MeleeHitEvent>(OnSlash);
        SubscribeLocalEvent<WGDespoilerComponent, WGCatalyzeEvent>(OnCatalyze);
        SubscribeLocalEvent<WGDespoilerComponent, WGOozingWoundsEvent>(OnOoze);
        SubscribeLocalEvent<WGDespoilerComponent, XenoLeapStoppedEvent>(OnAcidLanding);
        SubscribeLocalEvent<WGDespoilerComponent, WGAcidBarrageEvent>(OnBarrage);
        SubscribeLocalEvent<WGDespoilerComponent, WGBarrageDoAfter>(OnVolley);
        SubscribeLocalEvent<WGAcidPayloadComponent, ProjectileHitEvent>(OnAcidHit, after: [typeof(CMClusterGrenadeSystem)]);
        SubscribeLocalEvent<WGParatoxinClawsComponent, MeleeHitEvent>(OnCoatedSlash);
        SubscribeLocalEvent<WGParatoxinClawsComponent, WGDrainingBiteEvent>(OnBite);
        SubscribeLocalEvent<UserAcidedComponent, GetVerbsEvent<Verb>>(OnCleanAcid);
    }

    private void OnStoredArmor(Entity<WGDissolverComponent> entity, ref CMGetArmorEvent args)
    {
        args.XenoArmor -= entity.Comp.Charges * 2;
    }

    private void OnStore(Entity<WGDissolverComponent> entity, ref WGStoreAcidEvent args)
    {
        if (args.Handled || entity.Comp.Charges >= 5 || entity.Comp.NextSpit > _timing.CurTime ||
            !_rmcActions.TryUseAction(args) || !_acidPlasma.TryRemovePlasmaPopup(entity.Owner, 100))
            return;

        args.Handled = true;
        ChangeReserve(entity, 1);
    }

    private void ChangeReserve(Entity<WGDissolverComponent> entity, int delta)
    {
        entity.Comp.Charges += delta;
        Dirty(entity);
        _armor.UpdateArmorValue(entity.Owner);
        _popup.PopupPredicted(Loc.GetString("wg-acid-charge", ("count", entity.Comp.Charges),
            ("loss", entity.Comp.Charges * 2)), entity, entity);
    }

    private void OnJet(Entity<WGDissolverComponent> entity, ref WGCorrosiveSpitEvent args)
    {
        if (!args.Handled && _rmcActions.TryUseAction(args))
            args.Handled = FireReserve(entity, args.Target, "WGPiercingSpit", 1);
    }

    private void OnBlob(Entity<WGDissolverComponent> entity, ref WGAcidBlobEvent args)
    {
        if (!args.Handled && _rmcActions.TryUseAction(args))
            args.Handled = FireReserve(entity, args.Target, "WGAcidBlob", 1);
    }

    private void OnBreath(Entity<WGDissolverComponent> entity, ref WGEnzymaticBreathEvent args)
    {
        if (!args.Handled && _rmcActions.TryUseAction(args))
            args.Handled = FireReserve(entity, args.Target, "WGAcidDroplet", 5);
    }

    private bool FireReserve(Entity<WGDissolverComponent> entity, EntityCoordinates target, EntProtoId projectile, int count)
    {
        if (entity.Comp.NextSpit > _timing.CurTime || !TryComp<XenoSpitComponent>(entity, out var spit) ||
            !_xenoProjectile.TryShoot(entity, target, 45, projectile, spit.Sound, count,
                count == 1 ? Angle.Zero : Angle.FromDegrees(20), 25))
            return false;

        var stored = entity.Comp.Charges > 0;
        entity.Comp.NextSpit = _timing.CurTime + TimeSpan.FromSeconds(stored ? 1 : 11);
        if (stored)
            ChangeReserve(entity, -1);
        Dirty(entity);
        return true;
    }

    private void OnWound(Entity<WGDespoilerComponent> entity, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased)
            GainPressure(entity);
    }

    private void OnSlash(Entity<WGDespoilerComponent> entity, ref MeleeHitEvent args)
    {
        foreach (var hit in args.HitEntities)
        {
            if (_acid.IsAcidChassis(hit))
            {
                GainPressure(entity);
                if (entity.Comp.Pressure >= 3)
                    _acid.CoatSurface(hit, entity.Owner);
                break;
            }
            if (!IsPrey(hit))
                continue;
            GainPressure(entity);
            if (_net.IsServer && entity.Comp.Pressure >= 3)
                Coat(hit);
            break;
        }
    }

    private void GainPressure(Entity<WGDespoilerComponent> entity)
    {
        if (_net.IsClient || _timing.CurTime < entity.Comp.LastGain + TimeSpan.FromSeconds(1))
            return;

        if (_timing.CurTime > entity.Comp.LastGain + TimeSpan.FromSeconds(10))
            entity.Comp.Pressure = 0;
        entity.Comp.LastGain = _timing.CurTime;
        if (entity.Comp.Pressure < 4)
            _popup.PopupEntity(Loc.GetString("wg-acid-pressure", ("count", ++entity.Comp.Pressure)), entity, entity);
    }

    private void OnCatalyze(Entity<WGDespoilerComponent> entity, ref WGCatalyzeEvent args)
    {
        if (_net.IsClient || args.Handled || entity.Comp.EmpoweredUntil > _timing.CurTime ||
            !_rmcActions.TryUseAction(args))
            return;
        if (entity.Comp.Pressure == 0 || _timing.CurTime > entity.Comp.LastGain + TimeSpan.FromSeconds(10))
        {
            _popup.PopupEntity(Loc.GetString("wg-acid-empty"), entity, entity);
            return;
        }

        entity.Comp.Pressure--;
        entity.Comp.EmpoweredUntil = _timing.CurTime + TimeSpan.FromSeconds(10);
        _popup.PopupEntity(Loc.GetString("wg-acid-ready"), entity, entity);
        args.Handled = true;
    }

    private bool ConsumePressure(Entity<WGDespoilerComponent> entity)
    {
        var active = entity.Comp.EmpoweredUntil > _timing.CurTime;
        entity.Comp.EmpoweredUntil = TimeSpan.Zero;
        return active;
    }

    private void OnOoze(Entity<WGDespoilerComponent> entity, ref WGOozingWoundsEvent args)
    {
        if (args.Handled || _net.IsClient || !_rmcActions.TryUseAction(args) ||
            !_acidPlasma.TryRemovePlasmaPopup(entity.Owner, 80, predicted: false))
            return;

        var damage = Comp<DamageableComponent>(entity).TotalDamage;
        Splash(entity, damage >= 266 ? 3f : damage >= 114 ? 2f : 1.5f, ConsumePressure(entity));
        args.Handled = true;
    }

    private void OnAcidLanding(Entity<WGDespoilerComponent> entity, ref XenoLeapStoppedEvent args)
    {
        if (_net.IsServer && !TerminatingOrDeleted(entity))
            Splash(entity, 1.5f, ConsumePressure(entity), landing: true);
    }

    private void OnBarrage(Entity<WGDespoilerComponent> entity, ref WGAcidBarrageEvent args)
    {
        if (args.Handled || _net.IsClient || !_rmcActions.TryUseAction(args))
            return;

        if (!InBarrageRange(entity, args.Target))
        {
            _popup.PopupEntity(Loc.GetString("wg-acid-too-close"), entity, entity);
            return;
        }

        var ev = new WGBarrageDoAfter(GetNetCoordinates(args.Target));
        args.Handled = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, entity, 1f, ev, entity));
    }

    private bool InBarrageRange(EntityUid xeno, EntityCoordinates at)
    {
        var origin = _transform.GetMapCoordinates(xeno);
        var target = _transform.ToMapCoordinates(at);
        return origin.InRange(target, 8f) && !origin.InRange(target, 3.49f);
    }

    private void OnVolley(Entity<WGDespoilerComponent> entity, ref WGBarrageDoAfter args)
    {
        if (_net.IsClient || args.Handled || args.Cancelled)
            return;
        var target = GetCoordinates(args.Target);
        if (!InBarrageRange(entity, target))
            return;

        var empowered = entity.Comp.EmpoweredUntil > _timing.CurTime;
        var projectile = empowered ? "WGCatalyzedBarrageSpit" : "WGBarrageSpit";
        args.Handled = _xenoProjectile.TryShoot(entity, target, 100, projectile, null, empowered ? 7 : 4,
            Angle.FromDegrees(15), 22, predicted: false);
        if (args.Handled)
            ConsumePressure(entity);
    }

    private bool IsPrey(EntityUid uid)
    {
        return HasComp<MobStateComponent>(uid) && !HasComp<XenoComponent>(uid) &&
               !HasComp<MechComponent>(uid) && !_mobState.IsDead(uid);
    }

    private void OnAcidHit(Entity<WGAcidPayloadComponent> projectile, ref ProjectileHitEvent args)
    {
        if (_net.IsClient || args.Handled || HasComp<XenoComponent>(args.Target))
            return;
        if (projectile.Comp.Barrage)
        {
            var chassis = _acid.IsAcidChassis(args.Target);
            if (Comp<ProjectileComponent>(projectile).Shooter is not { } shooter || !Exists(shooter) ||
                !_acidProjectiles.InTravelRange(projectile.Owner, 3.5f, chassis ? args.Target : null))
                return;
            if (chassis)
            {
                var multiplier = projectile.Comp.Catalyzed ? 2 : 1;
                _acid.DamageChassis(args.Target, 18 * multiplier, 24 * multiplier, shooter);
                if (TryComp<WGDespoilerComponent>(shooter, out var attacker))
                    GainPressure((shooter, attacker));
            }
            else if (IsPrey(args.Target))
            {
                var dealt = _damageable.TryChangeDamage(args.Target,
                    new DamageSpecifier { DamageDict = { ["Heat"] = 6 } }, origin: shooter);
                if (dealt != null && dealt.GetTotal() > 0 && TryComp<WGDespoilerComponent>(shooter, out var despoiler))
                    GainPressure((shooter, despoiler));
            }
        }

        // Barrage must pass its range check before a hit can coat a chassis.
        if (!projectile.Comp.Toxin)
            _acid.CoatSurface(args.Target, projectile.Owner);

        if (projectile.Comp.Splash)
            Splash(projectile, 1.4f, false, args.Target);
        else if (IsPrey(args.Target))
        {
            if (projectile.Comp.Toxin)
                Dose(args.Target, 5);
            else
                Coat(args.Target);
        }

        if (projectile.Comp.Barrage)
        {
            var splatter = SpawnAtPosition("WGBarrageSplatter", Transform(projectile).Coordinates);
            _hive.SetSameHive(projectile.Owner, splatter);
        }
    }

    private void Splash(EntityUid center, float radius, bool empowered, EntityUid? primary = null, bool landing = false)
    {
        foreach (var hit in _acidLookup.GetEntitiesInRange(_transform.GetMapCoordinates(center), radius))
        {
            var surface = _acid.IsAcidSurface(hit);
            if ((!surface && !IsPrey(hit)) || !_acidInteraction.InRangeUnobstructed(center, hit, radius))
                continue;

            if (surface)
            {
                if (hit != primary)
                    _acid.CoatSurface(hit, center);
                if (landing)
                    _acid.SnareChassis(hit, TimeSpan.FromSeconds(2));
                continue;
            }

            Coat(hit);
            if (empowered)
            {
                _stun.TryParalyze(hit, TimeSpan.FromSeconds(0.65), true);
                _damageable.TryChangeDamage(hit, new DamageSpecifier { DamageDict = { ["Heat"] = 10 } });
            }
        }
    }

    private void Coat(EntityUid victim)
    {
        if (TryComp<UserAcidedComponent>(victim, out var acid))
        {
            var limit = acid.AppliedAt + TimeSpan.FromSeconds(24);
            if (acid.ExpiresAt < limit)
            {
                var extended = acid.ExpiresAt + TimeSpan.FromSeconds(4);
                acid.ExpiresAt = extended > limit ? limit : extended;
            }
        }
        else
        {
            acid = EnsureComp<UserAcidedComponent>(victim);
            acid.Duration = TimeSpan.FromSeconds(8);
            acid.ExpiresAt = _timing.CurTime + acid.Duration;
            acid.Damage = new DamageSpecifier { DamageDict = { ["Heat"] = 1 } };
            _popup.PopupEntity(Loc.GetString("wg-acid-warn"), victim, victim);
        }
        Dirty(victim, acid);
    }

    private void OnCleanAcid(Entity<UserAcidedComponent> entity, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || args.User != entity.Owner)
            return;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-acid-clean"),
            Act = () => Resist(entity.Owner),
        });
    }

    private void OnCoatedSlash(Entity<WGParatoxinClawsComponent> entity, ref MeleeHitEvent args)
    {
        if (_net.IsServer)
        {
            foreach (var hit in args.HitEntities)
            {
                if (IsPrey(hit))
                    Dose(hit, 5);
            }
        }
    }

    private void Dose(EntityUid victim, int dose)
    {
        var toxin = EnsureComp<WGParatoxinComponent>(victim);
        if (toxin.Stacks == 0)
            toxin.NextTick = _timing.CurTime + TimeSpan.FromSeconds(2);
        toxin.Stacks = Math.Min(30, toxin.Stacks + dose);
        _popup.PopupEntity(Loc.GetString("wg-paratoxin-dose", ("count", toxin.Stacks)), victim, victim);
    }

    private void OnBite(Entity<WGParatoxinClawsComponent> entity, ref WGDrainingBiteEvent args)
    {
        if (_net.IsClient || args.Handled || !IsPrey(args.Target) ||
            !TryComp<WGParatoxinComponent>(args.Target, out var toxin) || toxin.Stacks < 5 ||
            !_rmcActions.TryUseAction(args) || !_acidPlasma.TryRemovePlasmaPopup(entity.Owner, 60, predicted: false))
            return;

        var intensity = toxin.Stacks / 5;
        toxin.Stacks /= 2;
        _stun.TryParalyze(args.Target, TimeSpan.FromSeconds(0.2 * intensity), true);
        if (_solution.TryGetSolution(args.Target, "chemicals", out var solution, out var contents))
        {
            foreach (var reagent in contents.GetReagentPrototypes(_prototypeManager).Keys)
            {
                if (reagent.Group == "Medicine")
                    _solution.RemoveReagent(solution.Value, reagent.ID, intensity);
            }
        }
        args.Handled = true;
    }

    private void UpdateParatoxin(TimeSpan now)
    {
        if (_net.IsClient)
            return;
        var query = EntityQueryEnumerator<WGParatoxinComponent>();
        while (query.MoveNext(out var victim, out var toxin))
        {
            if (now < toxin.NextTick)
                continue;
            toxin.NextTick = now + TimeSpan.FromSeconds(2);
            if (toxin.Stacks <= 0 || !IsPrey(victim))
            {
                RemCompDeferred<WGParatoxinComponent>(victim);
                continue;
            }
            _damageable.TryChangeDamage(victim, new DamageSpecifier { DamageDict = { ["Asphyxiation"] = 1 + toxin.Stacks / 10 } });
            toxin.Stacks = Math.Max(0, toxin.Stacks - 2);
        }
    }
}
