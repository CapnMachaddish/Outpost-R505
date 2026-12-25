using System.Linq;
using Content.Server.Objectives.Components.Targets;
using Content.Shared._WG.RaceSynth.SpareBay;
using Content.Shared._WG.RaceSynth.Workshop;
using Content.Shared.Access.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction.Components;
using Content.Shared.Item;
using Content.Shared.Kitchen.Components;
using Content.Shared.Materials;
using Content.Shared.Mobs.Components;
using Content.Shared.PDA;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceSynth.Workshop;

/// <summary>Material in: sheets, ore, scrap and broken gear, broken down with a loss.</summary>
public sealed partial class WGConverterSystem
{
    private void InitializeFeed()
    {
        SubscribeLocalEvent<WGConverterBodyComponent, WGConverterFeedDoAfterEvent>(OnFed);
    }

    /// <summary>Why the converter won't take something, or null when it will take at least one of it.</summary>
    public LocId? FeedRefusal(Entity<WGConverterComponent> converter, EntityUid item)
    {
        if (!HasComp<ItemComponent>(item) || HasComp<MobStateComponent>(item) ||
            !TryComp(item, out PhysicalCompositionComponent? made) || made.MaterialComposition.Count == 0)
            return "wg-converter-refuse-nothing";

        // Someone's papers, limb or goal, and tools that are fixed to a body.
        if (HasComp<IdCardComponent>(item) || HasComp<PdaComponent>(item) || HasComp<StealTargetComponent>(item) ||
            HasComp<OrganComponent>(item) || HasComp<BodyPartComponent>(item) ||
            HasComp<UnremoveableComponent>(item) || HasComp<WGSpareToolComponent>(item) || HasComp<WGSynthPrintedComponent>(item))
            return "wg-converter-refuse-item";

        if (made.MaterialComposition.Keys.Any(material => !converter.Comp.Accepts.ContainsKey(material)))
            return "wg-converter-refuse-rare";

        if (TryComp(item, out ContainerManagerComponent? holder) &&
            _containers.GetAllContainers(item, holder).Any(container => container.ContainedEntities.Any(held => !HasComp<SolutionComponent>(held))))
            return "wg-converter-refuse-full-item";

        if (HoldsLiquid(item))
            return "wg-converter-refuse-liquid";

        var one = Kept(converter, made, 1).Values.Sum();
        if (one <= 0)
            return "wg-converter-refuse-nothing";

        return one > Room(converter) ? "wg-converter-refuse-no-room" : null;
    }

    /// <summary>
    /// Whether something still holds a liquid that would be lost with it. What a thing can be ground into is a solution too, and
    /// doesn't count. Sheets and ore hold nothing else, whatever theirs is called: space quartz names one it doesn't have.
    /// </summary>
    private bool HoldsLiquid(EntityUid item)
    {
        if (HasComp<MaterialComponent>(item) || !TryComp(item, out SolutionContainerManagerComponent? manager))
            return false;

        var ground = CompOrNull<ExtractableComponent>(item)?.GrindableSolution;
        return _solutions.EnumerateSolutions((item, manager), wgMake: false)
                   .Any(solution => solution.Name != ground && solution.Solution.Comp.Solution.Volume > FixedPoint2.Zero) ||
               _solutions.EnumerateSolutions(manager)
                   .Any(solution => solution.Name != ground && solution.Solution.Volume > FixedPoint2.Zero);
    }

    /// <summary>What still fits, with what a running print would put back if it were stopped already counted.</summary>
    private int Room(Entity<WGConverterComponent> converter)
    {
        var room = converter.Comp.MaxStock - Total(converter);
        if (CompOrNull<OrganComponent>(converter)?.Body is { } body && TryComp(body, out WGConverterPrintingComponent? printing) &&
            _prototypes.TryIndex(printing.Recipe, out var recipe))
            room -= recipe.Materials.Values.Sum();

        return room;
    }

    /// <summary>What is kept of some of an item, by the material it is kept as. Always rounded down.</summary>
    private static Dictionary<ProtoId<MaterialPrototype>, int> Kept(Entity<WGConverterComponent> converter, PhysicalCompositionComponent made, int count)
    {
        var kept = new Dictionary<ProtoId<MaterialPrototype>, int>();
        foreach (var (material, amount) in made.MaterialComposition)
        {
            if (!converter.Comp.Accepts.TryGetValue(material, out var into))
                continue;

            kept[into] = kept.GetValueOrDefault(into) + (int) MathF.Floor(amount * count * converter.Comp.Yield);
        }

        return kept;
    }

    /// <summary>Starts to feed something in reach to the converter. False, with the reason shown, when it won't go in.</summary>
    public bool TryStartFeed(Entity<WGConverterBodyComponent> ent, EntityUid item)
    {
        if (_ready.Refuses(ent) || !TryGetConverter(ent, out var converter))
            return false;

        if (HasFailed(converter))
        {
            _ready.Tell(ent, "wg-converter-failed");
            return false;
        }

        if (FeedRefusal(converter, item) is { } refusal)
        {
            _ready.Tell(ent, refusal);
            return false;
        }

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent.Owner, converter.Comp.FeedTime, new WGConverterFeedDoAfterEvent(), ent.Owner, item)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnFed(Entity<WGConverterBodyComponent> ent, ref WGConverterFeedDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } item || EntityManager.IsQueuedForDeletion(item))
            return;

        args.Handled = true;
        if (!TryGetConverter(ent, out var converter) || HasFailed(converter) || FeedRefusal(converter, item) != null ||
            !TryComp(item, out PhysicalCompositionComponent? made))
            return;

        // As much of a pile as there is room for.
        var count = 1;
        if (TryComp(item, out StackComponent? stack))
        {
            var room = Room(converter);
            var perItem = MathF.Max(1f, made.MaterialComposition.Values.Sum() * converter.Comp.Yield);
            count = Math.Clamp((int) (room / perItem), 1, Math.Max(1, stack.Count));
        }

        var kept = Kept(converter, made, count);
        var name = Name(item);
        if (stack == null)
            QueueDel(item);
        else if (!_stacks.Use(item, count, stack))
            return;

        foreach (var (material, amount) in kept)
            converter.Comp.Stock[material] = converter.Comp.Stock.GetValueOrDefault(material) + amount;

        RefreshWeight(ent, converter);
        _audio.PlayPvs(converter.Comp.FeedSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-converter-fed",
            ("item", name),
            ("sheets", MathF.Round(Total(converter) / (float) Sheet, 1)),
            ("max", converter.Comp.MaxStock / Sheet)), ent, ent);
    }
}
