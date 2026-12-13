using Content.Shared._WG.BloodChemistry;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Content.Shared.Temperature;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Timing;

namespace Content.Server._WG.BloodChemistry;

/// <summary>
/// Finds the blood meal for a blood reagent and runs one active meal per drinker: the boon and the cost tick once a
/// second until their ends, and the components they granted are taken back when they stop.
/// </summary>
public sealed partial class WGBloodMealSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    /// <summary>The meal for any blood bitten from an animal, whatever its reagent.</summary>
    public static readonly ProtoId<WGBloodMealPrototype> AnimalMeal = "WGBloodMealAnimal";

    /// <summary>The meal for a blood reagent no meal lists.</summary>
    public static readonly ProtoId<WGBloodMealPrototype> UnknownMeal = "WGBloodMealUnknown";

    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1);

    private readonly Dictionary<string, WGBloodMealPrototype> _byReagent = new();
    private readonly List<EntityUid> _finished = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<WGBloodMealActiveComponent, ComponentShutdown>(OnActiveShutdown);
        SubscribeLocalEvent<WGBloodMealInsulationComponent, ModifyChangedTemperatureEvent>(OnModifyTemperature);
        LoadMeals();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<WGBloodMealPrototype>() || args.WasModified<WGBloodChemistryPrototype>())
            LoadMeals();
    }

    /// <summary>Indexes the meals by reagent and logs a reagent two meals claim or a chemistry's blood none covers.</summary>
    private void LoadMeals()
    {
        _byReagent.Clear();
        foreach (var meal in ProtoMan.EnumeratePrototypes<WGBloodMealPrototype>())
        {
            foreach (var reagent in meal.Reagents)
            {
                if (!_byReagent.TryAdd(reagent.Id, meal))
                    Log.Error($"wgBloodMeal {meal.ID}: reagent {reagent.Id} is already the meal of {_byReagent[reagent.Id].ID}");
            }
        }

        foreach (var chemistry in ProtoMan.EnumeratePrototypes<WGBloodChemistryPrototype>())
        {
            if (!_byReagent.ContainsKey(chemistry.Reagent.Id))
                Log.Error($"wgBloodChemistry {chemistry.ID}: no wgBloodMeal covers its reagent {chemistry.Reagent.Id}");

            foreach (var other in chemistry.OtherReagents)
            {
                if (!_byReagent.ContainsKey(other.Id))
                    Log.Error($"wgBloodChemistry {chemistry.ID}: no wgBloodMeal covers its reagent {other.Id}");
            }
        }

        foreach (var special in new[] { AnimalMeal, UnknownMeal })
        {
            if (!ProtoMan.HasIndex(special))
                Log.Error($"wgBloodMeal {special.Id} is missing");
        }
    }

    /// <summary>The meal of a blood reagent, or the unknown meal for one no meal lists.</summary>
    public WGBloodMealPrototype GetMeal(string reagent)
    {
        return _byReagent.TryGetValue(reagent, out var meal) ? meal : ProtoMan.Index(UnknownMeal);
    }

    /// <summary>The meal of any blood bitten from an animal.</summary>
    public WGBloodMealPrototype GetAnimalMeal()
    {
        return ProtoMan.Index(AnimalMeal);
    }

    /// <summary>
    /// Starts a meal's boon and cost on a drinker, ending the meal already active there first. A meal with neither
    /// leaves the active one alone. A meal's <see cref="WGBloodMealPrototype.MaxBoon"/> shortens the boon.
    /// </summary>
    public void Begin(EntityUid drinker, WGBloodMealPrototype meal, TimeSpan boon, TimeSpan cost)
    {
        if (!meal.HasBoon && !meal.HasCost)
            return;

        WGBloodMealActiveComponent active;
        if (TryComp(drinker, out WGBloodMealActiveComponent? existing))
        {
            active = existing;
            Stop(drinker, active);
        }
        else
        {
            active = AddComp<WGBloodMealActiveComponent>(drinker);
        }

        if (meal.MaxBoon is { } max && max < boon)
            boon = max;
        if (!meal.HasBoon || boon < TimeSpan.Zero)
            boon = TimeSpan.Zero;
        if (!meal.HasCost || cost < TimeSpan.Zero)
            cost = TimeSpan.Zero;

        var now = _timing.CurTime;
        active.Meal = meal.ID;
        active.BoonEnd = now + boon;
        active.CostStart = meal.CostFollowsBoon ? active.BoonEnd : now;
        active.CostEnd = active.CostStart + cost;
        active.NextTick = now + TickInterval;
        Tick((drinker, active), meal, now);
    }

    /// <summary>Ends the drinker's active meal at once, taking back what it granted.</summary>
    public void End(EntityUid drinker)
    {
        if (HasComp<WGBloodMealActiveComponent>(drinker))
            RemComp<WGBloodMealActiveComponent>(drinker);
    }

    /// <summary>
    /// The drinker's active meal with the time left on its boon and on its cost. A cost that follows its boon counts
    /// its wait as time left.
    /// </summary>
    public bool TryGetActive(EntityUid drinker, out WGBloodMealPrototype? meal, out TimeSpan boonLeft, out TimeSpan costLeft)
    {
        meal = null;
        boonLeft = TimeSpan.Zero;
        costLeft = TimeSpan.Zero;
        if (!TryComp(drinker, out WGBloodMealActiveComponent? active) || !ProtoMan.TryIndex(active.Meal, out meal))
            return false;

        var now = _timing.CurTime;
        if (active.BoonEnd > now)
            boonLeft = active.BoonEnd - now;
        if (active.CostEnd > now)
            costLeft = active.CostEnd - now;
        return true;
    }

    /// <summary>Whether the drinker's active meal is in its cost now, not waiting for its boon to end.</summary>
    public bool IsCostRunning(EntityUid drinker)
    {
        return TryComp(drinker, out WGBloodMealActiveComponent? active) && active.CostRunning;
    }

    /// <summary>Applies a meal's always effects for one intake, with the volume drunk as the reagent quantity.</summary>
    public void ApplyAlways(EntityUid drinker, WGBloodMealPrototype meal, float volume)
    {
        if (meal.Always.Count == 0 || volume <= 0f)
            return;

        Run(drinker, meal.Always, FixedPoint2.New(volume));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGBloodMealActiveComponent>();
        while (query.MoveNext(out var uid, out var active))
        {
            if (active.NextTick > now)
                continue;

            active.NextTick = now + TickInterval;
            if (!ProtoMan.TryIndex(active.Meal, out var meal) || !Tick((uid, active), meal, now))
                _finished.Add(uid);
        }

        foreach (var uid in _finished)
            RemComp<WGBloodMealActiveComponent>(uid);
        _finished.Clear();
    }

    /// <summary>Starts, runs or stops the boon and the cost for this second; false once both are over.</summary>
    private bool Tick(Entity<WGBloodMealActiveComponent> ent, WGBloodMealPrototype meal, TimeSpan now)
    {
        var (uid, active) = ent;
        var alive = !_mobState.IsDead(uid);

        if (now < active.BoonEnd)
        {
            if (!active.BoonRunning)
            {
                Grant(uid, meal.BoonComponents, active.BoonGranted);
                active.BoonRunning = true;
            }

            if (alive)
                Run(uid, meal.Boon, FixedPoint2.New(1));
        }
        else if (active.BoonRunning)
        {
            Revoke(uid, active.BoonGranted);
            active.BoonRunning = false;
        }

        if (now >= active.CostStart && now < active.CostEnd)
        {
            if (!active.CostRunning)
            {
                Grant(uid, meal.CostComponents, active.CostGranted);
                active.CostRunning = true;
            }

            if (alive)
                Run(uid, meal.Cost, FixedPoint2.New(1));
        }
        else if (active.CostRunning)
        {
            Revoke(uid, active.CostGranted);
            active.CostRunning = false;
        }

        return now < active.BoonEnd || now < active.CostEnd;
    }

    /// <summary>Takes back everything the active meal granted and marks both halves stopped.</summary>
    private void Stop(EntityUid uid, WGBloodMealActiveComponent active)
    {
        Revoke(uid, active.BoonGranted);
        Revoke(uid, active.CostGranted);
        active.BoonRunning = false;
        active.CostRunning = false;
    }

    private void OnActiveShutdown(Entity<WGBloodMealActiveComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent.Owner))
            Stop(ent.Owner, ent.Comp);
    }

    /// <summary>Runs effects on the drinker as a metabolising reagent of the given quantity would.</summary>
    private void Run(EntityUid uid, List<EntityEffect> effects, FixedPoint2 quantity)
    {
        if (effects.Count == 0)
            return;

        var args = new EntityEffectReagentArgs(uid, EntityManager, null, null, quantity, null, null, FixedPoint2.New(1));
        foreach (var effect in effects)
        {
            if (effect.ShouldApply(args, _random))
                effect.Effect(args);
        }
    }

    /// <summary>Adds the components the drinker lacks and records their types; ones it already has are left alone.</summary>
    private void Grant(EntityUid uid, ComponentRegistry components, List<Type> granted)
    {
        foreach (var (_, entry) in components)
        {
            var type = entry.Component.GetType();
            if (HasComp(uid, type))
                continue;

            var added = (Component) _serialization.CreateCopy(entry.Component, notNullableOverride: true);
            AddComp(uid, added);
            granted.Add(type);
        }
    }

    /// <summary>Removes the components a meal granted.</summary>
    private void Revoke(EntityUid uid, List<Type> granted)
    {
        foreach (var type in granted)
            RemComp(uid, type);
        granted.Clear();
    }

    /// <summary>Scales the heat a granted insulation lets in or out; the body's own heat never passes this event.</summary>
    private void OnModifyTemperature(Entity<WGBloodMealInsulationComponent> ent, ref ModifyChangedTemperatureEvent args)
    {
        args.TemperatureDelta *= args.TemperatureDelta >= 0f
            ? ent.Comp.HeatingCoefficient
            : ent.Comp.CoolingCoefficient;
    }
}
