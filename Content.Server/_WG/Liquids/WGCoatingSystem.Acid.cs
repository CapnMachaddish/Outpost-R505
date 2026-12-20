using Content.Server.EntityEffects.Effects;
using Content.Shared._WG.Vehicles.Hardpoint;
using Content.Shared.Vehicle.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Chemistry;
using Content.Shared.Clothing.Components;
using Content.Shared.Damage;
using Content.Shared.EntityEffects;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Materials;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs.Components;
using Content.Shared._WG.ArmorSpecialization;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Wolfmed.Wounds;

namespace Content.Server._WG.Liquids;

/// <summary>One finite exposure on an existing surface, independent of cosmetic stains underneath.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGAcidFilmComponent : Component
{
    public ReagentPrototype Reagent = default!;
    public HealthChange Burn = default!;
    public FixedPoint2 Remaining;
    public int Ticks;
    public EntityUid? Wearer;
    public FixedPoint2 Exposure;
    public TimeSpan Applied;
    [AutoPausedField] public TimeSpan Next;
    public WGStain Mark;
}

/// <summary>Acid-frayed cloth lets more of a later corrosive splash through.</summary>
[RegisterComponent]
public sealed partial class WGEtchedClothComponent : Component
{
    [DataField] public float Wear;
}

public sealed partial class WGCoatingSystem
{
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private WGCivilianSpecializationSystem _specializations = default!;

    private const int AcidTicks = 4;
    private static readonly TimeSpan AcidInterval = TimeSpan.FromSeconds(2);
    private readonly List<EntityUid> _due = new();
    private TimeSpan _nextAcid;

    private WGStain SurfaceMark(EntityUid uid) => TryComp<WGAcidFilmComponent>(uid, out var film)
        ? film.Mark
        : CompOrNull<WGCoatingComponent>(uid)?.Own ?? default;

    /// <summary>Only a dose-scaled caustic touch effect can leave active acid. Never replay a whole reaction.</summary>
    private bool TryCoatAcid(EntityUid target, Solution mix)
    {
        HealthChange? burn = null;
        ReagentPrototype? acid = null;
        var dose = FixedPoint2.Zero;
        foreach (var (id, amount) in mix.Contents)
        {
            if (amount <= dose || !_proto.TryIndex<ReagentPrototype>(id.Prototype, out var reagent) ||
                reagent.ReactiveEffects == null || !reagent.ReactiveEffects.TryGetValue("Acidic", out var group) ||
                !group.Methods.Contains(ReactionMethod.Touch))
                continue;
            foreach (var effect in group.Effects)
            {
                if (effect is not HealthChange { ScaleByQuantity: true } health ||
                    health.Damage.DamageDict.Count != 1 || health.Damage.DamageDict.GetValueOrDefault("Caustic") <= 0)
                    continue;
                burn = health;
                acid = reagent;
                dose = amount;
                break;
            }
        }
        if (acid == null || burn == null)
            return false;

        var surface = Surface(target);
        var film = EnsureComp<WGAcidFilmComponent>(surface);
        if (film.Ticks == 0)
            film.Next = _time.CurTime + AcidInterval;
        var impacts = film.Reagent == acid ? film.Mark.Impacts : null;
        if (film.Reagent == acid)
            dose += film.Remaining;
        film.Applied = _time.CurTime;
        film.Reagent = acid;
        film.Burn = burn;
        film.Remaining = FixedPoint2.Min(20, dose);
        film.Ticks = AcidTicks;
        film.Mark = new WGStain(mix.GetColor(_proto).WithAlpha(1f), WGFinish.Acid,
            Math.Min(1f, film.Remaining.Float() / 18f), film.Mark.Coverage > 0 ? film.Mark.Seed : _random.NextFloat(1, 100),
            film.Next + AcidInterval * (AcidTicks - 1), Impacts: impacts);
        Refresh(surface);
        if (target != surface)
            Refresh(target);
        return true;
    }

    /// <summary>Spend three quarters of the incoming acid on direct contact with a body. The rest can be rinsed off.</summary>
    internal void PressureBurn(EntityUid target, Solution hit)
    {
        if (!HasComp<MobStateComponent>(target))
            return;

        var surface = Surface(target);
        if (!TryComp<WGAcidFilmComponent>(surface, out var film) || film.Applied != _time.CurTime)
            return;

        var dose = FixedPoint2.FromCents(hit.GetTotalPrototypeQuantity(film.Reagent.ID).Value * 3 / 4);
        if (dose <= 0 || dose >= film.Remaining)
            return;

        film.Remaining -= dose;
        film.Mark = film.Mark with { Coverage = Math.Min(1f, film.Remaining.Float() / 18f) };
        Refresh(surface);
        if (surface != target)
            Refresh(target);
        Corrode(surface, target, film, dose, direct: true);
    }

    /// <summary>Locate the wet film on the hull without adding a second corrosion effect.</summary>
    internal void MarkAcidImpact(EntityUid target, EntityUid source)
    {
        if (!TryComp<WGAcidFilmComponent>(target, out var film) || film.Applied != _time.CurTime ||
            !Chassis(target) || TerminatingOrDeleted(source))
            return;

        var marks = HitPatch(film.Mark.Impacts ?? new WGSpitPattern(), ImpactPoint(target, source) * 0.86f);
        film.Mark = film.Mark with { Impacts = marks };
        Refresh(target);
    }

    private bool Chassis(EntityUid uid) => HasComp<MechComponent>(uid) || HasComp<VehicleComponent>(uid) ||
        HasComp<HardpointSlotsComponent>(uid) && HasComp<HardpointIntegrityComponent>(uid);

    /// <summary>A worn garment exposes its current wearer. A detached garment spends its dose on itself.</summary>
    private EntityUid ContactTarget(EntityUid surface)
    {
        var parent = Transform(surface).ParentUid;
        return HasComp<InventoryComponent>(parent) && Surface(parent) == surface ? parent : surface;
    }

    private void WashAcid(EntityUid surface, float strength, Immersion water = default)
    {
        if (!TryComp<WGAcidFilmComponent>(surface, out var film))
            return;

        var target = ContactTarget(surface);
        var removed = FixedPoint2.Min(film.Remaining, FixedPoint2.New(strength * 20f));
        Disperse(water, film.Mark, removed.Float() / 18f);
        film.Remaining -= removed;
        if (film.Remaining <= 0)
            RemComp<WGAcidFilmComponent>(surface);
        else
            film.Mark = film.Mark with { Coverage = Math.Min(1f, film.Remaining.Float() / 18f) };
        Refresh(surface);
        if (surface != target)
            Refresh(target);
    }

    /// <summary>Deep chemical burns already have their own damage loop until the wound is rinsed.</summary>
    private bool HasActiveBurn(EntityUid target)
    {
        foreach (var (part, _) in _body.GetBodyChildren(target))
        {
            if (HasComp<WolfmedChemicalBurnComponent>(part))
                return true;
        }
        return false;
    }

    private WGAcidFilmComponent? _pulsing;

    /// <summary>Count only damage that reached this wearer during contact or a pulse.</summary>
    private void OnPartDamage(ref WolfmedPartDamageEvent hit)
    {
        if (hit.DamageType.Id != "Caustic" || hit.Amount <= 0 ||
            !TryComp<WGAcidFilmComponent>(Surface(hit.Body), out var film) ||
            film != _pulsing && (film.Applied != _time.CurTime || hit.Origin != null))
            return;

        if (film.Wearer != hit.Body)
        {
            film.Wearer = hit.Body;
            film.Exposure = 0;
        }
        film.Exposure += hit.Amount;
        hit = hit with { CausticExposure = film.Exposure };
    }

    private float CorrosionRate(EntityUid uid)
    {
        if (MetaData(uid).EntityPrototype is not { } prototype)
            return 0;
        if (Chemistry.Susceptible.Contains(prototype.ID))
            return 1f;
        if (!Transform(uid).Anchored || HasComp<ItemComponent>(uid) || HasComp<MobStateComponent>(uid) ||
            !TryComp<PhysicalCompositionComponent>(uid, out var composition))
            return 0;

        var sum = 0f;
        var total = 0;
        foreach (var (material, units) in composition.MaterialComposition)
        {
            if (!Chemistry.Corrosion.TryGetValue(material, out var factor) || factor <= 0f)
                return 0;
            sum += units * factor;
            total += units;
        }
        return total > 0 ? sum / total : 0f;
    }

    /// <summary>Resolve the material multiplier once per hit. Vehicle heat uses normal hardpoint routing.</summary>
    private bool Susceptible(EntityUid uid, out float scale)
    {
        scale = 0f;
        if (!HasComp<DamageableComponent>(uid))
            return false;
        if (Chassis(uid))
            return true;
        scale = CorrosionRate(uid);
        return scale > 0f || HasComp<ItemComponent>(uid);
    }

    private void Corrode(EntityUid uid, EntityUid target, WGAcidFilmComponent film, FixedPoint2 dose, bool direct = false)
    {
        var rate = film.Burn.Damage.DamageDict["Caustic"].Float();
        var residual = Chemistry.Reagents.GetValueOrDefault(film.Reagent.ID)?.Residual ?? 0;
        var ramp = direct ? 1f : 0.7f + (AcidTicks - film.Ticks) * 0.2f;
        var amount = Math.Min(4f, dose.Float() * (residual > 0 ? residual : rate) * ramp);
        if (amount <= 0 || _specializations.BlocksTouch(target, film.Reagent))
            return;

        if (!HasComp<MobStateComponent>(uid) && Susceptible(uid, out var scale))
        {
            // Steel's flat impact reduction would absorb every pulse. Only opted-in structures bypass it.
            var structure = scale > 0f;
            if (structure)
                amount *= scale;
            var type = structure && Comp<DamageableComponent>(uid).Damage.DamageDict.ContainsKey("Structural")
                ? "Structural" : "Heat";
            _damage.TryChangeDamage(uid, new DamageSpecifier { DamageDict = { [type] = amount } },
                ignoreResistances: structure);
        }
        if (HasComp<ClothingComponent>(uid) && !TerminatingOrDeleted(uid))
        {
            var cloth = EnsureComp<WGEtchedClothComponent>(uid);
            amount = Math.Min(4f, amount * (1f + cloth.Wear * 0.25f));
            cloth.Wear = Math.Min(1f, cloth.Wear + amount / 40f);
        }
        if (!HasComp<MobStateComponent>(target) || !TryComp<ReactiveComponent>(target, out var reactive) ||
            reactive.ReactiveGroups == null || !reactive.ReactiveGroups.TryGetValue("Acidic", out var methods) ||
            !methods.Contains(ReactionMethod.Touch) || !direct && HasActiveBurn(target))
            return;

        var args = new EntityEffectReagentArgs(target, EntityManager, null, null,
            FixedPoint2.New(amount / rate), film.Reagent, ReactionMethod.Touch, 1);
        if (!film.Burn.ShouldApply(args, _random))
            return;

        _pulsing = film;
        try
        {
            film.Burn.Effect(args);
        }
        finally
        {
            _pulsing = null;
        }
    }

    /// <summary>Spend the finite surface dose in four increasingly damaging pulses.</summary>
    private void UpdateAcid()
    {
        var now = _time.CurTime;
        if (now < _nextAcid)
            return;
        _nextAcid = now + TimeSpan.FromSeconds(0.2);
        var query = EntityQueryEnumerator<WGAcidFilmComponent>();
        while (query.MoveNext(out var uid, out var film))
        {
            if (film.Next <= now)
                _due.Add(uid);
        }
        foreach (var uid in _due)
        {
            if (TerminatingOrDeleted(uid) || !TryComp<WGAcidFilmComponent>(uid, out var film))
                continue;

            var target = ContactTarget(uid);
            var dose = FixedPoint2.FromCents(film.Remaining.Value / film.Ticks);
            film.Remaining -= dose;
            film.Next += AcidInterval;
            Corrode(uid, target, film, dose);
            if (--film.Ticks == 0 && !TerminatingOrDeleted(uid))
            {
                RemComp<WGAcidFilmComponent>(uid);
                Refresh(uid);
                if (target != uid)
                    Refresh(target);
            }
        }
        _due.Clear();
    }
}
