using System.Linq;
using Content.Server._WG.Farming;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.Cooking;
using Content.Shared._WG.Farming;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Examine;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared.Nutrition;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Server.Temperature.Components;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cooking;

/// <summary>A home-cooked dish's buff, given to whoever finishes it.</summary>
[RegisterComponent]
public sealed partial class WGMealComponent : Component
{
    [DataField(required: true)]
    public List<WGMealTrait> Traits = new();

    [DataField]
    public float Strength = 1f;

    [DataField]
    public float Minutes = 10f;

    /// <summary>Preserved food (jerky, dried fish, pickles) never goes stale.</summary>
    [DataField]
    public bool NeverStale;

    /// <summary>Seconds it has stood since it was made; it goes stale over <see cref="WGMealSystem.StaleAfter"/>.</summary>
    [DataField]
    public float Age;

    /// <summary>Who is eating it, from the last bite: the food's own events name whoever holds the spoon instead.</summary>
    [ViewVariables]
    public EntityUid? Eater;

    /// <summary>The seasonings on it, at most two (<c>wgSeasoning</c> IDs).</summary>
    [DataField]
    public List<string> Seasonings = new();

    /// <summary>It was spoon-fed to someone lying down, so its buff lasts longer.</summary>
    [ViewVariables]
    public bool Tended;

    /// <summary>How neatly it was plated on a platter, 0 for not at all; eaten, it gives that much more comfort.</summary>
    [DataField]
    public float Plated;
}

/// <summary>Someone's one meal buff: what it does, how strong, and until when.</summary>
[RegisterComponent, Access(typeof(WGMealSystem))]
public sealed partial class WGWellFedComponent : Component
{
    [ViewVariables]
    public List<WGMealTrait> Traits = new();

    [ViewVariables]
    public float Strength = 1f;

    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>Raised on a dish that was just finished. Cancelled, it does its eater no more good than plain food.</summary>
[ByRefEvent]
public record struct WGMealTakenEvent(EntityUid Eater, bool Cancelled = false);

/// <summary>Meal buffs.</summary>
public sealed partial class WGMealSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private BloodstreamSystem _blood = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    /// <summary>Seconds a dish stays at full strength, and by when it is fully stale (half strength).</summary>
    public const float FreshFor = 600f;
    public const float StaleAfter = 2400f;

    private static readonly float[] QualityStrength = { 1f, 1.25f, 1.5f, 2f };
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(5);
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMealComponent, ConsumeDoAfterEvent>(OnBite, before: [typeof(FoodSystem), typeof(DrinkSystem)]);
        SubscribeLocalEvent<WGMealComponent, AfterFullyEatenEvent>(OnEaten);
        SubscribeLocalEvent<WGMealComponent, ExaminedEvent>(OnMealExamined);
        SubscribeLocalEvent<WGMealBuffEvent>(OnBuffEvent);
        SubscribeLocalEvent<WGWellFedComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<WGWellFedComponent, ExaminedEvent>(OnFedExamined);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _seasonings = null);
        InitializeSeasoning();
        InitializeGarnish();
        InitializeComfort();
        InitializeTending();
        InitializeCombat();
        InitializeCup();
    }

    /// <summary>A dish's strength now: its own, by quality, by freshness.</summary>
    public float Strength(Entity<WGMealComponent> meal)
    {
        var quality = CompOrNull<WGProduceQualityComponent>(meal)?.Quality ?? WGCropQuality.Normal;
        return meal.Comp.Strength * QualityStrength[(int) quality] * Freshness(meal.Comp);
    }

    /// <summary>1 while fresh, easing to 0.5 once stale.</summary>
    public static float Freshness(WGMealComponent meal)
    {
        if (meal.NeverStale || meal.Age <= FreshFor)
            return 1f;
        return 1f - 0.5f * Math.Clamp((meal.Age - FreshFor) / (StaleAfter - FreshFor), 0f, 1f);
    }

    private void OnBite(Entity<WGMealComponent> ent, ref ConsumeDoAfterEvent args)
    {
        if (args.Cancelled || args.Target is not { } eater)
            return;

        ent.Comp.Eater = eater;
        if (Tend(args.User, eater))
            ent.Comp.Tended = true;
    }

    /// <summary>The buff goes to whoever ate the dish, also when someone else fed it to them.</summary>
    private void OnEaten(Entity<WGMealComponent> ent, ref AfterFullyEatenEvent args)
    {
        var eater = ent.Comp.Eater ?? args.User;
        var taken = new WGMealTakenEvent(eater);
        RaiseLocalEvent(ent, ref taken);
        if (taken.Cancelled)
            return;

        // Spoon-fed to someone lying down, it stays with them half as long again.
        var minutes = ent.Comp.Tended ? ent.Comp.Minutes * 1.5f : ent.Comp.Minutes;
        Give(eater, ent.Comp.Traits, Strength(ent), minutes, popup: true);
        AteHomeCooking(eater);
        if (ent.Comp.Plated > 0f)
            AddComfort(eater, PlatedComfort * ent.Comp.Plated);

        var finished = new WGDishFinishedEvent(eater, ent.Comp.Traits, minutes);
        RaiseLocalEvent(eater, ref finished, true);
    }

    private void OnBuffEvent(ref WGMealBuffEvent args)
    {
        if (_mobs.IsDead(args.Target))
            return;

        if (args.Cup)
        {
            GiveCup(args.Target, args.Traits, args.Strength, args.Minutes);
            AddComfort(args.Target, args.Comfort);
            ShareCup(args.Target);
            return;
        }

        Give(args.Target, args.Traits, args.Strength, args.Minutes, popup: false);
        AddComfort(args.Target, args.Comfort);
    }

    /// <summary>Gives the one meal buff, replacing any other; the same buff again is just kept up.</summary>
    public void Give(EntityUid target, List<WGMealTrait> traits, float strength, float minutes, bool popup)
    {
        if (traits.Count == 0)
            return;

        if (_mobs.IsDead(target))
            return;

        var wasFast = TraitStrength(target, WGMealTrait.Energising);
        var fed = EnsureComp<WGWellFedComponent>(target);
        var trimmed = traits.Take(3).ToList();
        var same = fed.Traits.SequenceEqual(trimmed);
        fed.Traits = trimmed;
        fed.Strength = same ? Math.Max(fed.Strength, strength) : strength;
        var until = _timing.CurTime + TimeSpan.FromMinutes(minutes);
        fed.Until = same && fed.Until > until ? fed.Until : until;
        // A soup gives its buff again on every sip; only a change in the speed bonus needs the speed worked out again.
        if (!MathHelper.CloseTo(wasFast, TraitStrength(target, WGMealTrait.Energising)))
            _speed.RefreshMovementSpeedModifiers(target);
        if (popup)
            _popup.PopupEntity(Loc.GetString("wg-meal-fed", ("traits", Describe(fed.Traits))), target, target);
    }

    private string Describe(List<WGMealTrait> traits)
    {
        return string.Join(", ", traits.Select(t => Loc.GetString("wg-meal-trait-" + t.ToString().ToLowerInvariant())));
    }

    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _next)
            return;
        _next = _timing.CurTime + Tick;
        var seconds = (float) Tick.TotalSeconds;

        // Dishes go stale, half as fast in a fridge.
        var meals = EntityQueryEnumerator<WGMealComponent>();
        while (meals.MoveNext(out var uid, out var meal))
        {
            if (!meal.NeverStale && meal.Age < StaleAfter)
                meal.Age += InFridge(uid) ? seconds * 0.5f : seconds;
        }

        _expired.Clear();
        _expiredCups.Clear();
        _buffed.Clear();
        var fed = EntityQueryEnumerator<WGWellFedComponent>();
        while (fed.MoveNext(out var uid, out var buff))
        {
            if (_timing.CurTime >= buff.Until)
                _expired.Add(uid);
            else
                _buffed.Add(uid);
        }

        var cups = EntityQueryEnumerator<WGWarmCupComponent>();
        while (cups.MoveNext(out var uid, out var cup))
        {
            if (_timing.CurTime >= cup.Until)
                _expiredCups.Add(uid);
            else
                _buffed.Add(uid);
        }

        // Removed before the speed refresh, or the refresh still sees the buff and keeps its speed bonus.
        foreach (var uid in _expired)
        {
            RemComp<WGWellFedComponent>(uid);
            _speed.RefreshMovementSpeedModifiers(uid);
            _popup.PopupEntity(Loc.GetString("wg-meal-worn-off"), uid, uid);
        }

        foreach (var uid in _expiredCups)
        {
            RemComp<WGWarmCupComponent>(uid);
            _speed.RefreshMovementSpeedModifiers(uid);
            _popup.PopupEntity(Loc.GetString("wg-cup-worn-off"), uid, uid);
        }

        // The dead get nothing from it.
        foreach (var uid in _buffed)
        {
            if (!TerminatingOrDeleted(uid) && !_mobs.IsDead(uid))
                Apply(uid, seconds);
        }

        UpdateComfort(seconds);
    }

    private readonly List<EntityUid> _expired = new();
    private readonly List<EntityUid> _expiredCups = new();
    private readonly HashSet<EntityUid> _buffed = new();
    private readonly HashSet<WGMealTrait> _traits = new();

    /// <summary>A trait's strength from the meal or the cup, whichever is stronger; 0 if neither has it.</summary>
    public float TraitStrength(EntityUid uid, WGMealTrait trait)
    {
        var best = 0f;
        if (TryComp<WGWellFedComponent>(uid, out var fed) && fed.Traits.Contains(trait))
            best = fed.Strength;
        if (TryComp<WGWarmCupComponent>(uid, out var cup) && cup.Traits.Contains(trait))
            best = Math.Max(best, cup.Strength);
        return best;
    }

    /// <summary>Applies the meal's and the cup's traits; a trait both give works once, at the stronger.</summary>
    private void Apply(EntityUid uid, float seconds)
    {
        _traits.Clear();
        if (TryComp<WGWellFedComponent>(uid, out var fed))
            _traits.UnionWith(fed.Traits);
        if (TryComp<WGWarmCupComponent>(uid, out var cup))
            _traits.UnionWith(cup.Traits);

        // Comfort makes a good meal go further.
        var comfort = ComfortFactor(uid);
        foreach (var trait in _traits)
        {
            var s = TraitStrength(uid, trait) * comfort;
            switch (trait)
            {
                case WGMealTrait.Hearty:
                    // A pet with a stomach and no hunger of its own takes the buff and nothing from this part of it.
                    if (TryComp<HungerComponent>(uid, out var hunger))
                        _hunger.ModifyHunger(uid, 0.4f * s * seconds / 5f, hunger);
                    break;
                case WGMealTrait.Fresh:
                    var heal = new DamageSpecifier();
                    heal.DamageDict["Blunt"] = -0.3f * s;
                    heal.DamageDict["Slash"] = -0.2f * s;
                    heal.DamageDict["Heat"] = -0.2f * s;
                    _damage.TryChangeDamage(uid, heal, true, false);
                    break;
                case WGMealTrait.Fortifying:
                    _blood.TryModifyBleedAmount(uid, -0.3f * s);
                    break;
                case WGMealTrait.Warming:
                case WGMealTrait.Cooling:
                    if (TryComp<TemperatureComponent>(uid, out var temp))
                    {
                        var target = NormalTemperature(uid);
                        var cold = temp.CurrentTemperature < target - 2f;
                        var hot = temp.CurrentTemperature > target + 2f;
                        if (trait == WGMealTrait.Warming && cold)
                            _temperature.ForceChangeTemperature(uid, MathF.Min(target, temp.CurrentTemperature + 0.6f * s), temp);
                        else if (trait == WGMealTrait.Cooling && hot)
                            _temperature.ForceChangeTemperature(uid, MathF.Max(target, temp.CurrentTemperature - 0.6f * s), temp);
                    }
                    break;
                default:
                    ApplyCupTrait(uid, trait, s);
                    break;
            }
        }
    }

    /// <summary>The temperature a body keeps itself at, which a warming or cooling meal brings it back to. An Avali's is below freezing.</summary>
    public float NormalTemperature(EntityUid uid)
    {
        return TryComp<ThermalRegulatorComponent>(uid, out var regulator) ? regulator.NormalBodyTemperature : 310.15f;
    }

    private void OnRefreshSpeed(Entity<WGWellFedComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        ApplyEnergising(ent, args);
    }

    /// <summary>Energising from the meal or the cup, once: about 6% for an ordinary dish, at most 12%, gentler than stimulants.</summary>
    private void ApplyEnergising(EntityUid uid, RefreshMovementSpeedModifiersEvent args)
    {
        var strength = TraitStrength(uid, WGMealTrait.Energising);
        if (strength <= 0f)
            return;
        var bonus = 1f + Math.Min(0.12f, 0.06f * strength);
        args.ModifySpeed(bonus, bonus);
    }

    /// <summary>Whether the item sits in a fridge or freezer of some kind.</summary>
    public bool InFridge(EntityUid uid)
    {
        if (!_containers.TryGetContainingContainer(uid, out var container))
            return false;
        var id = MetaData(container.Owner).EntityPrototype?.ID ?? string.Empty;
        return id.Contains("Fridge", StringComparison.OrdinalIgnoreCase) || id.Contains("Freezer", StringComparison.OrdinalIgnoreCase);
    }

    private void OnMealExamined(Entity<WGMealComponent> ent, ref ExaminedEvent args)
    {
        var fresh = Freshness(ent.Comp);
        var key = ent.Comp.NeverStale ? "wg-meal-keeps" : ent.Comp.Age <= FreshFor * 0.5f ? "wg-meal-hot"
            : ent.Comp.Age <= FreshFor ? "wg-meal-warm" : fresh > 0.5f ? "wg-meal-cold" : "wg-meal-stale";
        args.PushMarkup(Loc.GetString(key));
        args.PushMarkup(Loc.GetString("wg-meal-gives", ("traits", Describe(ent.Comp.Traits))));
        if (ent.Comp.Seasonings.Count > 0)
            args.PushMarkup(Loc.GetString("wg-meal-seasoned", ("with", SeasoningNames(ent.Comp))));
        ExaminePlated(ent, args);
    }

    private void OnFedExamined(Entity<WGWellFedComponent> ent, ref ExaminedEvent args)
    {
        if (args.Examiner == args.Examined)
            args.PushMarkup(Loc.GetString("wg-meal-self", ("traits", Describe(ent.Comp.Traits))));
    }
}
