using System.Linq;
using Content.Server.Crayon;
using Content.Server.Kitchen.Components;
using Content.Server.Light.Components;
using Content.Server.Nutrition.Components;
using Content.Server.Shuttles.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IgnitionSource;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Light.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Paper;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Tag;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceGoblin;

/// <summary>
/// Tells rubbish that can be used up from rubbish with something in it. A bottle with a drop of poison, a packet with a
/// pill or a note someone wrote is never taken, so nothing disappears or hides that way.
/// </summary>
public sealed partial class WGScrapSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tags = default!;

    private static readonly ProtoId<TagPrototype> TrashTag = "Trash";

    /// <summary>How far a goblin reaches for rubbish on the floor.</summary>
    public const float Reach = 1.5f;

    /// <summary>The damage of a human's bare hand.</summary>
    private const int BareHand = 5;

    /// <summary>
    /// Whether something is rubbish at all, whatever is in it. The Trash tag is on everything a rubbish bag takes, from
    /// crayons and full cartons to cut-off arms, so it needs to be litter or scraps besides, and good for nothing else.
    /// Broken glass is no rubbish either: a tool full of it would carry blades past a search.
    /// </summary>
    public bool IsRubbish(EntityUid uid)
    {
        return HasComp<ItemComponent>(uid)
               && HasTrashTag(uid)
               && (HasComp<SpaceGarbageComponent>(uid) || TryComp<FoodComponent>(uid, out var food) && food.RequiresSpecialDigestion)
               && !HasUse(uid)
               && !IsWeapon(uid);
    }

    /// <summary>Whether something is sharp, or hits harder than a bare hand.</summary>
    private bool IsWeapon(EntityUid uid)
    {
        return HasComp<SharpComponent>(uid)
               || TryComp<MeleeWeaponComponent>(uid, out var melee) && melee.Damage is { } damage && damage.GetTotal() > BareHand;
    }

    /// <summary>Whether a rubbish bag takes it, which says little.</summary>
    public bool HasTrashTag(EntityUid uid)
    {
        return _tags.HasTag(uid, TrashTag);
    }

    private bool HasUse(EntityUid uid)
    {
        return HasComp<IgnitionSourceComponent>(uid)
               || HasComp<SmokableComponent>(uid)
               || HasComp<ExpendableLightComponent>(uid)
               || TryComp<LightBulbComponent>(uid, out var bulb) && bulb.State == LightBulbState.Normal
               || HasComp<CrayonComponent>(uid)
               || HasComp<UtensilComponent>(uid)
               || HasComp<StorageComponent>(uid)
               || HasComp<ItemSlotsComponent>(uid)
               || HasComp<StackComponent>(uid)
               || HasComp<InjectorComponent>(uid)
               || HasComp<HyposprayComponent>(uid)
               || HasComp<BodyPartComponent>(uid)
               || HasComp<OrganComponent>(uid);
    }

    /// <summary>Why something can't be used up as rubbish, as a loc id, or null.</summary>
    public string? Refusal(EntityUid uid)
    {
        return !IsRubbish(uid) ? "wg-goblin-scrap-not-rubbish" : IsEmpty(uid) ? null : "wg-goblin-scrap-not-empty";
    }

    /// <summary>The rubbish a goblin can use: what they were asked to use, then what they hold, then what lies nearest.</summary>
    public List<EntityUid> InReach(EntityUid user, EntityUid? first = null)
    {
        var found = new List<EntityUid>();
        if (first is { } asked && Refusal(asked) == null && CanReach(user, asked))
            found.Add(asked);

        found.AddRange(_hands.EnumerateHeld(user).Where(held => held != first && Refusal(held) == null));

        var here = _transform.GetMapCoordinates(user);
        found.AddRange(_lookup.GetEntitiesInRange(here, Reach, LookupFlags.Dynamic | LookupFlags.Sundries)
            .Where(loose => loose != first && Refusal(loose) == null && !_containers.IsEntityInContainer(loose) && CanReach(user, loose))
            .OrderBy(loose => (_transform.GetMapCoordinates(loose).Position - here.Position).LengthSquared())
            .ThenBy(loose => loose.Id));
        return found;
    }

    /// <summary>Whether a loose or held item can be taken by a user. Nothing is taken out of anyone else's hands or bags.</summary>
    public bool CanReach(EntityUid user, EntityUid item)
    {
        if (TerminatingOrDeleted(item) || EntityManager.IsQueuedForDeletion(item))
            return false;

        return _hands.IsHolding(user, item)
               || !_containers.IsEntityInContainer(item) && !Transform(item).Anchored && _interaction.InRangeUnobstructed(user, item, Reach);
    }

    /// <summary>Moves something from a user's hands or the floor into a container.</summary>
    public bool TakeInto(EntityUid user, EntityUid item, BaseContainer container)
    {
        return _hands.IsHolding(user, item)
            ? _hands.TryDropIntoContainer(user, item, container)
            : CanReach(user, item) && _containers.Insert(item, container);
    }

    /// <summary>Nothing inside, nothing written on it, and no liquid but what it is made with.</summary>
    private bool IsEmpty(EntityUid uid)
    {
        if (TryComp<PaperComponent>(uid, out var paper) && !string.IsNullOrWhiteSpace(paper.Content))
            return false;

        if (TryComp<ContainerManagerComponent>(uid, out var manager)
            && manager.Containers.Values.Any(container => container.ContainedEntities.Any(inside => !HasComp<SolutionComponent>(inside))))
            return false;

        if (!TryComp<SolutionContainerManagerComponent>(uid, out var solutions))
            return true;

        // Only scraps are made of something. A bottle that comes full is no less full for it.
        var own = HasComp<FoodComponent>(uid) ? OwnReagents(uid) : new HashSet<string>();
        foreach (var (_, solution) in _solutions.EnumerateSolutions((uid, solutions)))
        {
            if (solution.Comp.Solution.Contents.Any(reagent => !own.Contains(reagent.Reagent.Prototype)))
                return false;
        }

        return true;
    }

    /// <summary>What an item of this kind is spawned with, such as the scraps in a packet.</summary>
    private HashSet<string> OwnReagents(EntityUid uid)
    {
        var own = new HashSet<string>();
        if (Prototype(uid) is not { } prototype
            || !prototype.TryComp<SolutionContainerManagerComponent>(out var solutions, _factory)
            || solutions.Solutions is not { } made)
            return own;

        foreach (var solution in made.Values)
        {
            foreach (var reagent in solution.Contents)
            {
                own.Add(reagent.Reagent.Prototype);
            }
        }

        return own;
    }
}
