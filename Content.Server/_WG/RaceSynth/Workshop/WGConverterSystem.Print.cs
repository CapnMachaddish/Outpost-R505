using System.Linq;
using Content.Server._WG.RaceSynth.EnergyCoil;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Destructible;
using Content.Server.Nutrition.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.RaceSynth.Workshop;
using Content.Shared._WG.Synthetics;
using Content.Shared.Chemistry.Components;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Kitchen.Components;
using Content.Shared.Materials;
using Content.Shared.Research.Prototypes;
using Content.Shared.Stacks;
using Content.Shared.Tools.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceSynth.Workshop;

/// <summary>Patterns learned by holding a thing, and printing them from the store.</summary>
public sealed partial class WGConverterSystem
{
    private readonly List<Entity<WGConverterPrintingComponent>> _done = new();

    private void InitializePrint()
    {
        SubscribeLocalEvent<WGConverterBodyComponent, WGConverterLearnDoAfterEvent>(OnLearned);
        SubscribeLocalEvent<WGSynthPrintedComponent, ComponentStartup>(OnPrintedStartup);
        // Last, or a printed cell would still sell for the charge in it.
        SubscribeLocalEvent<WGSynthPrintedComponent, PriceCalculationEvent>(OnPrintedPrice,
            after: new[] { typeof(BatterySystem), typeof(WGEnergyCoilSystem) });
        SubscribeLocalEvent<WGSynthPrintedComponent, StackSplitEvent>(OnPrintedSplit);

        Subs.BuiEvents<WGConverterBodyComponent>(WGChassisPanelUiKey.Key, subs =>
        {
            subs.Event<WGConverterPrintMessage>(OnPrintMessage);
            subs.Event<WGConverterForgetMessage>(OnForgetMessage);
            subs.Event<WGConverterEmptyMessage>(OnEmptyMessage);
        });
    }

    #region Patterns

    /// <summary>
    /// Whether a recipe is a simple thing: it is on the converter's list, it makes one kind of item, and it takes nothing
    /// but materials the converter keeps. Everything not known to be simple is refused.
    /// </summary>
    public bool IsSimple(WGConverterComponent converter, LatheRecipePrototype recipe)
    {
        return converter.Recipes.Contains(recipe.ID) && recipe.Result != null && recipe.Materials.Count > 0 &&
               recipe.Entities.Count == 0 && recipe.Reagents.Count == 0 &&
               recipe.Materials.Keys.All(material => converter.Accepts.ContainsValue(material));
    }

    /// <summary>The recipe that makes an item, or null when it is nothing the converter can learn.</summary>
    public LatheRecipePrototype? FindPattern(WGConverterComponent converter, EntityUid item)
    {
        if (Prototype(item) is not { } prototype)
            return null;

        var stack = CompOrNull<StackComponent>(item)?.StackTypeId;
        LatheRecipePrototype? close = null;
        foreach (var id in converter.Recipes)
        {
            if (!_prototypes.TryIndex(id, out var recipe) || !IsSimple(converter, recipe) || recipe.Result is not { } result)
                continue;

            if (result.Id == prototype.ID)
                return recipe;

            // A charged cell teaches the empty one that is printed, and a full coil the single length.
            if (close == null && (IsKin(prototype, stack, result) ||
                                  converter.Samples.TryGetValue(prototype.ID, out var taught) && taught == id))
                close = recipe;
        }

        return close;
    }

    private bool IsKin(EntityPrototype item, string? stack, EntProtoId result)
    {
        if (!_prototypes.TryIndex(result, out var made))
            return false;

        if (stack != null || made.HasComp<StackComponent>(Factory))
            return made.TryComp(out StackComponent? other, Factory) && other.StackTypeId == stack;

        return _prototypes.EnumerateParents<EntityPrototype>(made.ID).Any(parent => parent.ID == item.ID) ||
               _prototypes.EnumerateParents<EntityPrototype>(item.ID).Any(parent => parent.ID == made.ID);
    }

    private LocId? LearnRefusal(Entity<WGConverterComponent> converter, EntityUid item)
    {
        if (FindPattern(converter, item) is not { } recipe)
            return "wg-converter-refuse-complex";

        if (converter.Comp.Patterns.Contains(recipe.ID))
            return "wg-converter-refuse-known";

        return converter.Comp.Patterns.Count >= converter.Comp.MaxPatterns ? "wg-converter-refuse-patterns-full" : null;
    }

    /// <summary>Starts to learn the item in the active hand. False, with the reason shown, when there is nothing to learn.</summary>
    public bool TryStartLearn(Entity<WGConverterBodyComponent> ent, EntityUid item)
    {
        if (_ready.Refuses(ent) || !TryGetConverter(ent, out var converter) || _hands.GetActiveItem(ent.Owner) != item)
            return false;

        if (HasFailed(converter))
        {
            _ready.Tell(ent, "wg-converter-failed");
            return false;
        }

        if (LearnRefusal(converter, item) is { } refusal)
        {
            _ready.Tell(ent, refusal);
            return false;
        }

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent.Owner, converter.Comp.LearnTime, new WGConverterLearnDoAfterEvent(), ent.Owner, item, item)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
        });
    }

    private void OnLearned(Entity<WGConverterBodyComponent> ent, ref WGConverterLearnDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } item)
            return;

        args.Handled = true;
        if (!TryGetConverter(ent, out var converter) || LearnRefusal(converter, item) != null ||
            FindPattern(converter, item) is not { } recipe)
            return;

        converter.Comp.Patterns.Add(recipe.ID);
        _popup.PopupEntity(Loc.GetString("wg-converter-learned", ("item", _lathe.GetRecipeName(recipe))), ent, ent);
    }

    private void OnForgetMessage(Entity<WGConverterBodyComponent> ent, ref WGConverterForgetMessage args)
    {
        if (args.Actor == ent.Owner && TryGetConverter(ent, out var converter))
            converter.Comp.Patterns.Remove(args.Recipe);
    }

    private void OnEmptyMessage(Entity<WGConverterBodyComponent> ent, ref WGConverterEmptyMessage args)
    {
        if (args.Actor != ent.Owner || _ready.Refuses(ent) || !TryGetConverter(ent, out var converter))
            return;

        _ready.Tell(ent, Spill(ent, converter) > 0 ? "wg-converter-emptied" : "wg-converter-refuse-empty");
    }

    #endregion

    #region Printing

    private static TimeSpan PrintTime(Entity<WGConverterComponent> converter, LatheRecipePrototype recipe) =>
        recipe.CompleteTime * converter.Comp.PrintTime;

    private static bool HasMaterials(Entity<WGConverterComponent> converter, LatheRecipePrototype recipe) =>
        recipe.Materials.All(cost => converter.Comp.Stock.GetValueOrDefault(cost.Key) >= cost.Value);

    private void OnPrintMessage(Entity<WGConverterBodyComponent> ent, ref WGConverterPrintMessage args)
    {
        if (args.Actor == ent.Owner)
            TryPrint(ent, args.Recipe);
    }

    /// <summary>Starts to print a learned pattern. False, with the reason shown, when it can't.</summary>
    public bool TryPrint(Entity<WGConverterBodyComponent> ent, string pattern)
    {
        if (_ready.Refuses(ent) || !TryGetConverter(ent, out var converter))
            return false;

        // The name comes from a client: only what this converter has learned, and only while it still counts as simple.
        if (!converter.Comp.Patterns.Contains(pattern) || !_prototypes.TryIndex<LatheRecipePrototype>(pattern, out var recipe) ||
            !IsSimple(converter, recipe))
            return false;

        if (PrintRefusal(ent, converter, recipe, out var cell) is { } refusal)
        {
            _ready.Tell(ent, refusal);
            return false;
        }

        foreach (var (material, amount) in recipe.Materials)
            converter.Comp.Stock[material] -= amount;

        _battery.ChangeCharge(cell, -converter.Comp.PrintCharge);
        var printing = AddComp<WGConverterPrintingComponent>(ent);
        printing.Recipe = recipe.ID;
        printing.EndsAt = _timing.CurTime + PrintTime(converter, recipe);

        SetPrinting(ent, true);
        RefreshWeight(ent, converter);
        _audio.PlayPvs(converter.Comp.PrintSound, ent);
        return true;
    }

    private LocId? PrintRefusal(EntityUid body, Entity<WGConverterComponent> converter, LatheRecipePrototype recipe, out EntityUid cell)
    {
        cell = default;
        if (HasFailed(converter))
            return "wg-converter-failed";

        if (HasComp<WGConverterPrintingComponent>(body))
            return "wg-converter-refuse-printing";

        if (!HasMaterials(converter, recipe))
            return "wg-converter-refuse-material";

        if (!_cells.TryGetBattery(body, out var battery) || battery.Value.Comp.CurrentCharge <= converter.Comp.PrintCharge)
            return "wg-converter-refuse-charge";

        cell = battery.Value.Owner;
        return null;
    }

    private void SetPrinting(Entity<WGConverterBodyComponent> body, bool on)
    {
        if (body.Comp.Printing == on)
            return;

        body.Comp.Printing = on;
        Dirty(body);
        _movement.RefreshMovementSpeedModifiers(body);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _done.Clear();
        var query = EntityQueryEnumerator<WGConverterPrintingComponent>();
        while (query.MoveNext(out var uid, out var printing))
        {
            if (_timing.CurTime >= printing.EndsAt)
                _done.Add((uid, printing));
        }

        foreach (var ent in _done)
            FinishPrint(ent);
    }

    private void FinishPrint(Entity<WGConverterPrintingComponent> ent)
    {
        // Out cold, shut down or cuffed at the end: the material goes back in store.
        if (_ready.Reason(ent) != null || !_prototypes.TryIndex(ent.Comp.Recipe, out var recipe) || recipe.Result is not { } result)
        {
            StopPrinting(ent);
            return;
        }

        RemComp(ent, ent.Comp);
        if (TryComp(ent, out WGConverterBodyComponent? body))
            SetPrinting((ent, body), false);

        for (var i = 0; i < recipe.ResultCount; i++)
        {
            var item = SpawnAtPosition(result, Transform(ent).Coordinates);
            MarkPrinted(item);
            _hands.PickupOrDrop(ent.Owner, item);
        }

        _popup.PopupEntity(Loc.GetString("wg-converter-printed", ("item", _lathe.GetRecipeName(recipe))), ent, ent);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent.Owner):actor} printed {recipe.ID} from their converter");
    }

    /// <summary>Stops a print and puts its material back in store. The charge is spent.</summary>
    private void StopPrinting(EntityUid uid)
    {
        if (!TryComp(uid, out WGConverterPrintingComponent? printing))
            return;

        RemComp(uid, printing);
        if (!TryComp(uid, out WGConverterBodyComponent? body))
            return;

        SetPrinting((uid, body), false);
        if (!TryComp(body.Converter, out WGConverterComponent? converter) || !_prototypes.TryIndex(printing.Recipe, out var recipe))
            return;

        foreach (var (material, amount) in recipe.Materials)
            converter.Stock[material] = converter.Stock.GetValueOrDefault(material) + amount;

        RefreshWeight((uid, body), (body.Converter, converter));
    }

    #endregion

    #region Printed things

    /// <summary>
    /// Marks an item as printed by a Synth. It has no price, even with charge in it, cargo won't take it, and no machine or
    /// tool gets material back out of it as it is. Cable that is laid and cut again is ordinary cable, at a loss.
    /// </summary>
    public void MarkPrinted(EntityUid item)
    {
        EnsureComp<WGSynthPrintedComponent>(item);
        EnsureComp<CargoSellBlacklistComponent>(item);
        RemComp<PhysicalCompositionComponent>(item);
        RemComp<ToolRefinableComponent>(item);
        // A printed limb is metal to a Synth's stomach: eaten, it would come back as charge.
        RemComp<FoodComponent>(item);
        RemComp<ExtractableComponent>(item);
        // What it comes filled with can be used and not poured out: a fire extinguisher sprays. An empty mug stays a mug.
        if (_solutions.TryGetDrainableSolution(item, out _, out var filled) && filled.Volume > FixedPoint2.Zero)
            RemComp<DrainableSolutionComponent>(item);
    }

    /// <summary>
    /// Smashed, a printed thing leaves nothing. A light takes 50 glass and 50 steel, and its shard welds into 100 glass,
    /// which sells for more. On startup, so that it holds for one loaded from a save too.
    /// </summary>
    private void OnPrintedStartup(Entity<WGSynthPrintedComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp(ent, out DestructibleComponent? destructible))
            return;

        foreach (var threshold in destructible.Thresholds)
            threshold.WgLeaveNothing();
    }

    private void OnPrintedPrice(Entity<WGSynthPrintedComponent> ent, ref PriceCalculationEvent args)
    {
        args.Price = 0;
        args.Handled = true;
    }

    private void OnPrintedSplit(Entity<WGSynthPrintedComponent> ent, ref StackSplitEvent args) => MarkPrinted(args.NewId);

    #endregion
}
