using Content.Shared._Goobstation.Flashbang;
using Content.Server._WG.Wolfmed.Life;
using Content.Server._WG.Wolfmed.Stasis;
using Content.Shared._Onyx.Body.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.BioAugments;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._White.Overlays;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Overlays;

namespace Content.Server._WG.BioAugments;

public sealed partial class WGBioAugmentSystem
{
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private WolfmedStasisSystem _stasis = default!;
    [Dependency] private WolfmedLifeSystem _life = default!;
    [Dependency] private OrganHealthSystem _organs = default!;
    [Dependency] private WoundDamageRoutingSystem _routing = default!;
    [Dependency] private WoundBleedingSystem _bleeding = default!;

    private const string Eyes = "WGNictitatingMembrane";
    private const string Heart = "WGSecondaryHeart";
    private const string Muscle = "WGHyperplasticMusculature";
    private const string Shell = "WGChitinousDermis";
    private const string Regen = "WGRegenerativeMycelium";
    private const float RegenPerTick = 1.5f;
    private static readonly string[] Physical = { "Slash", "Piercing", "Blunt" };

    private void InitializeEffects()
    {
        SubscribeLocalEvent<WGBioHostComponent, DamageModifyEvent>(OnDamage);
        SubscribeLocalEvent<WGBioHostComponent, FlashDurationMultiplierEvent>(OnFlash);
        SubscribeLocalEvent<WGBioHostComponent, ModifyPainGainEvent>(OnPain);
        SubscribeLocalEvent<WGChimeraAppearanceComponent, BodyPartAddedEvent>(OnPartAdded);
        SubscribeLocalEvent<WGChimeraAppearanceComponent, BodyPartRemovedEvent>(OnPartRemoved);
    }

    private static int Level(WGBioHostComponent host, string id) =>
        host.Reserve.Strength(id);

    private void OnPain(Entity<WGBioHostComponent> ent, ref ModifyPainGainEvent args)
    {
        args.Multiplier *= 1f - Level(ent.Comp, Heart) * 0.08f;
        if (ent.Comp.Reserve is { EmptyTicks: >= 4, DormantTicks: 0 })
            args.Multiplier *= 1.5f;
    }

    private void OnFlash(Entity<WGBioHostComponent> ent, ref FlashDurationMultiplierEvent args)
    {
        args.Multiplier *= 1f - Level(ent.Comp, Eyes) * 0.2f;
    }

    private void OnDamage(Entity<WGBioHostComponent> ent, ref DamageModifyEvent args)
    {
        var level = Level(ent.Comp, Shell);
        if (level == 0)
            return;

        foreach (var type in Physical)
        {
            if (!args.Damage.DamageDict.TryGetValue(type, out var amount) || amount <= 0)
                continue;

            var damage = amount.Float() * (1f - level * 0.05f);
            var absorbed = level == 3 ? Math.Min(ent.Comp.Shell, damage) : 0f;
            ent.Comp.Shell -= absorbed;
            args.Damage.DamageDict[type] = FixedPoint2.New(damage - absorbed);
        }
    }

    /// <summary>Remove only overlay components supplied by this mutation.</summary>
    private void Refresh(EntityUid uid, WGBioHostComponent host)
    {
        var eyes = Level(host, Eyes);
        if (eyes >= 2 && !HasComp<NightVisionComponent>(uid))
        {
            var night = new NightVisionComponent { Action = "ActionToggleNightVision" };
            AddComp(uid, night);
            host.Night = night;
        }
        else if (eyes < 2 && host.Night != null)
        {
            if (CompOrNull<NightVisionComponent>(uid) == host.Night)
                RemComp<NightVisionComponent>(uid);
            host.Night = null;
        }
        if (eyes >= 3 && !HasComp<ThermalVisionComponent>(uid))
            host.Thermal = AddComp<ThermalVisionComponent>(uid);
        else if (eyes < 3 && host.Thermal != null)
        {
            if (CompOrNull<ThermalVisionComponent>(uid) == host.Thermal)
                RemComp<ThermalVisionComponent>(uid);
            host.Thermal = null;
        }

        var status = EnsureComp<WGBioStatusComponent>(uid);
        status.Rate = host.Reserve.Rate(_proto);
        status.Muscle = Level(host, Muscle);
        RefreshMolt((uid, host));
        if (host.ArmBlade != null)
            status.Rate += 3600 / BladeSecondsPerUnit;
        if (host.Actions.TryGetValue(ArmBlade, out var bladeAction))
            _actions.SetToggled(bladeAction, host.ArmBlade != null);
        RefreshAppearance(uid, host.Reserve);
        RefreshAbilities(host, status);
        status.Weak = status.Rate > 0 && host.Reserve is { EmptyTicks: >= 10, DormantTicks: 0 };
        status.State = host.Reserve.Pack();
        _speed.RefreshMovementSpeedModifiers(uid);
        Dirty(uid, status);
    }

    /// <summary>Installed stages leave a physical mark even while their powers are dormant.</summary>
    private void RefreshAppearance(EntityUid uid, WGBioReserve reserve)
    {
        var stages = 0;
        foreach (var (id, stage) in reserve.Stages)
        {
            if (_proto.Index<WGBioAugmentPrototype>(id).Chimera)
                stages += stage;
        }

        if (stages == 0 || HasComp<WGChimeraMoltComponent>(uid))
        {
            RemComp<WGChimeraAppearanceComponent>(uid);
            return;
        }

        byte tier = stages switch { < 3 => 1, < 6 => 2, _ => 3 };
        var appearance = EnsureComp<WGChimeraAppearanceComponent>(uid);
        var changed = appearance.Tier != tier;
        appearance.Tier = tier;
        if (changed)
            RefreshArms((uid, appearance));
    }

    private void OnPartAdded(Entity<WGChimeraAppearanceComponent> ent, ref BodyPartAddedEvent args)
    {
        if (args.Part.Comp.PartType == BodyPartType.Arm)
            RefreshArms(ent);
    }

    private void OnPartRemoved(Entity<WGChimeraAppearanceComponent> ent, ref BodyPartRemovedEvent args)
    {
        if (args.Part.Comp.PartType == BodyPartType.Arm)
            RefreshArms(ent, args.Part.Owner);
    }

    /// <summary>Keep chitin on each side until its last arm is gone.</summary>
    private void RefreshArms(Entity<WGChimeraAppearanceComponent> ent, EntityUid? removed = null)
    {
        ent.Comp.LeftArm = false;
        ent.Comp.RightArm = false;
        if (ent.Comp.Tier >= 2)
        {
            foreach (var (uid, part) in _body.GetBodyChildrenOfType(ent, BodyPartType.Arm))
            {
                if (uid == removed)
                    continue;

                ent.Comp.LeftArm |= part.Symmetry == BodyPartSymmetry.Left;
                ent.Comp.RightArm |= part.Symmetry == BodyPartSymmetry.Right;
            }
        }
        Dirty(ent, ent.Comp);
    }

    public override void Update(float frameTime)
    {
        var now = _time.CurTime;
        UpdateExposure(now);
        UpdateSecretions(now);
        var query = EntityQueryEnumerator<WGBioHostComponent>();
        while (query.MoveNext(out var uid, out var host))
        {
            if (host.SenseUntil != TimeSpan.Zero)
                UpdateSense((uid, host), now);
            if (host.Sleeping || _mobs.IsDead(uid))
            {
                host.NextTick += TimeSpan.FromSeconds(frameTime);
                continue;
            }

            if (host.ArmBlade is { } blade)
                SustainBlade(uid, host, blade, now);
            if (host.SurgeUntil != TimeSpan.Zero && host.SurgeUntil <= now ||
                host.MoltUntil != TimeSpan.Zero && host.MoltUntil <= now)
                Refresh(uid, host);
            if (host.NextTick > now)
                continue;
            host.NextTick += Interval;
            Metabolize(uid, host);
        }
    }

    /// <summary>All mutations share the character’s metabolic cost regardless of anatomy.</summary>
    internal void Metabolize(EntityUid uid, WGBioHostComponent host)
    {
        var state = host.Reserve;
        var rate = state.Rate(_proto);

        var before = state.Fuel;
        if (rate > 0 && state.Tick(rate))
        {
            WarnDepletion(uid, before, state.Fuel);
            if (state.EmptyTicks >= 4)
                Reject(uid, state.EmptyTicks);
            else
                Sustain(uid, host);
        }
        Refresh(uid, host);
    }

    private void Warn(EntityUid uid, LocId message) =>
        _popup.PopupEntity(Loc.GetString(message), uid, uid, Content.Shared.Popups.PopupType.LargeCaution);

    /// <summary>Regenerate finite armor, treat wounds and support circulation.</summary>
    private void Sustain(EntityUid uid, WGBioHostComponent host)
    {
        if (Level(host, Shell) == 3)
            host.Shell = Math.Min(8, host.Shell + 2);

        var heart = Level(host, Heart);
        if (heart > 0)
            _bleeding.ApplyReagentBleeding(uid, -0.05f * heart);
        if (heart == 3 && host.Reserve.HeartCooldown == 0 && _life.InArrest(uid)
            && !_life.IsBrainDead(uid) && _life.EndArrest(uid))
        {
            host.Reserve.HeartCooldown = 20;
            Warn(uid, "wg-bio-restart");
        }

        var regen = Level(host, Regen);
        if (regen == 0 || _mobs.IsCritical(uid))
            return;

        var heal = new DamageSpecifier();
        foreach (var type in Physical)
        {
            _stasis.CloseWounds(uid, type, FixedPoint2.New(RegenPerTick * regen));
            if (regen >= 2)
                heal.DamageDict[type] = FixedPoint2.New(-RegenPerTick * (regen - 1));
        }
        if (!heal.Empty)
            _routing.TryApplyDamage(uid, heal, origin: uid, ignoreResistances: true, healWounds: false);
        if (regen == 3)
            ChangeOrgan(uid, true);
    }

    /// <summary>Rejection at two minutes, tissue loss at five, organ damage at ten, collapse at fifteen.</summary>
    private void Reject(EntityUid uid, int ticks)
    {
        if (ticks is 4 or 10 or 20 || ticks == 30 && !_life.InArrest(uid))
            Warn(uid, ticks switch
            {
                4 => "wg-bio-rejection",
                10 => "wg-bio-autophagy",
                20 => "wg-bio-systemic",
                _ => "wg-bio-collapse",
            });
        if (TryComp<HungerComponent>(uid, out var hunger))
            _hunger.ModifyHunger(uid, -4, hunger);
        if (ticks < 10)
            return;

        var injury = new DamageSpecifier();
        injury.DamageDict["Slash"] = FixedPoint2.New(ticks >= 30 ? 6 : 1);
        _routing.TryApplyDamage(uid, injury, ignoreResistances: true);
        _bleeding.ApplyReagentBleeding(uid, 0.1f);
        if (ticks >= 20)
            ChangeOrgan(uid, false);
        if (ticks >= 30 && !_life.InArrest(uid))
            _life.StartArrest(uid, "wg-bio-collapse");
    }

    private void ChangeOrgan(EntityUid uid, bool heal)
    {
        foreach (var (organ, _) in _body.GetBodyOrgans(uid))
        {
            if (!TryComp<WolfmedOrganComponent>(organ, out var health) || health.Health <= 0
                || heal && health.Health >= health.MaxHealth)
                continue;

            _organs.ChangeHealth((organ, health), FixedPoint2.New(heal ? RegenPerTick : -1f));
            break;
        }
    }
}
