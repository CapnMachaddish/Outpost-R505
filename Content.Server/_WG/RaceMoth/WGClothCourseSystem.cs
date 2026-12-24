using System.Linq;
using Content.Server._WG.Cooking;
using Content.Server.Atmos.Components;
using Content.Server.Nutrition.Components;
using Content.Server.Objectives.Components.Targets;
using Content.Server.Temperature.Components;
using Content.Shared._WG.RaceMoth;
using Content.Shared.Armor;
using Content.Shared.Clothing.Components;
using Content.Shared.Examine;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceMoth;

/// <summary>
/// Which garments a hearth cooks, into what, and who gets anything out of the dish. The cooking itself is
/// <see cref="WGCookingSystem"/>'s, which asks this again every second a garment is on the heat.
/// </summary>
public sealed partial class WGClothCourseSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tags = default!;

    /// <summary>What a moth's stomach takes raw.</summary>
    private static readonly ProtoId<TagPrototype> Cloth = "ClothMade";

    /// <summary>A garment that lets through less than this share of any kind of damage is armor. A winter coat lets 0.9 of heat through.</summary>
    private const float ArmorBelow = 0.895f;

    private List<WGClothCoursePrototype>? _courses;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGClothDishComponent, WGMealTakenEvent>(OnTaken);
        SubscribeLocalEvent<WGClothDishComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _courses = null);
    }

    /// <summary>The dish a garment cooks into, or null if it is no garment or may not be cooked.</summary>
    public WGClothCoursePrototype? CourseFor(EntityUid item)
    {
        return Refusal(item) == null ? DishOf(item) : null;
    }

    /// <summary>The dish a garment would cook into if nothing kept it off the heat.</summary>
    public WGClothCoursePrototype? DishOf(EntityUid item)
    {
        if (!IsClothes(item))
            return null;

        _courses ??= _proto.EnumeratePrototypes<WGClothCoursePrototype>()
            .OrderByDescending(course => course.Order)
            .ThenBy(course => course.ID)
            .ToList();
        return _courses.FirstOrDefault(course => Fits(item, course));
    }

    /// <summary>
    /// Why something worn may not go on the heat, as a loc id. Null if it may, and for anything that isn't worn. It doesn't
    /// ask for the cloth tag: an oven takes and burns other edible clothes too, and what is in them with it.
    /// </summary>
    public string? Refusal(EntityUid item)
    {
        if (PocketsFull(item))
            return "wg-cloth-course-full";

        return IsWorn(item) && HasComp<FoodComponent>(item) && (IsProtective(item) || HasComp<StealTargetComponent>(item))
            ? "wg-cloth-course-armor"
            : null;
    }

    /// <summary>Whether something worn has anything in its pockets or slots, which would be lost with it.</summary>
    public bool PocketsFull(EntityUid item)
    {
        return IsWorn(item) && HoldsSomething(item);
    }

    private bool IsClothes(EntityUid item)
    {
        return IsWorn(item) && HasComp<FoodComponent>(item) && _tags.HasTag(item, Cloth);
    }

    /// <summary>Clothing, but not a small animal that can be worn on the head.</summary>
    private bool IsWorn(EntityUid item)
    {
        return HasComp<ClothingComponent>(item) && !HasComp<MobStateComponent>(item);
    }

    private bool Fits(EntityUid item, WGClothCoursePrototype course)
    {
        if (course.Garments.Count == 0 && course.Insulation == null)
            return true;

        if (MetaData(item).EntityPrototype?.ID is { } id && course.Garments.Any(garment => garment.Id == id))
            return true;

        return course.Insulation is { } most && TryComp<TemperatureProtectionComponent>(item, out var coat)
               && coat.CoolingCoefficient <= most;
    }

    /// <summary>Armor, or a suit that holds pressure.</summary>
    private bool IsProtective(EntityUid item)
    {
        if (HasComp<PressureProtectionComponent>(item))
            return true;

        return TryComp<ArmorComponent>(item, out var armor)
               && (armor.Modifiers.Coefficients.Values.Any(share => share < ArmorBelow)
                   || armor.Modifiers.FlatReduction.Values.Any(flat => flat > 0f));
    }

    /// <summary>Whether anything was put in a garment's pockets or slots. A coat's own hood is part of the coat.</summary>
    private bool HoldsSomething(EntityUid garment)
    {
        if (!TryComp<ContainerManagerComponent>(garment, out var manager))
            return false;

        foreach (var container in _containers.GetAllContainers(garment, manager))
        {
            foreach (var inside in container.ContainedEntities)
            {
                if (TryComp<AttachedClothingComponent>(inside, out var part) && part.AttachedUid == garment)
                {
                    if (HoldsSomething(inside))
                        return true;

                    continue;
                }

                if (HasComp<ItemComponent>(inside) || HasComp<MobStateComponent>(inside))
                    return true;
            }
        }

        return false;
    }

    private void OnTaken(Entity<WGClothDishComponent> ent, ref WGMealTakenEvent args)
    {
        if (HasComp<WGClothEaterComponent>(args.Eater))
            return;

        args.Cancelled = true;
        _popup.PopupEntity(Loc.GetString("wg-cloth-course-fluff"), args.Eater, args.Eater);
    }

    private void OnExamined(Entity<WGClothDishComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-cloth-course-examine"));
    }
}
