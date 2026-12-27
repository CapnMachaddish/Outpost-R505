using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Conditions;
using Content.Shared._Shitmed.Medical.Surgery.Steps;
using Content.Shared._WG.Biotype;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Humanoid;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>A surgery for a flesh part with no room yet for an organ that bodies don't have by themselves.</summary>
[RegisterComponent]
public sealed partial class WGSurgeryOrganRoomConditionComponent : Component;

/// <summary>A step that makes room in the part for every such organ that can go in it.</summary>
[RegisterComponent]
public sealed partial class WGSurgeryOrganRoomStepComponent : Component;

/// <summary>Lets a surgeon put a transplanted gland or flight muscles in a body that was not made with a place for them.</summary>
public sealed partial class InnateOrganSurgerySystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedBodySystem _body = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSurgeryOrganRoomConditionComponent, SurgeryValidEvent>(OnValid);
        SubscribeLocalEvent<WGSurgeryOrganRoomStepComponent, SurgeryStepEvent>(OnStep);
        SubscribeLocalEvent<WGSurgeryOrganRoomStepComponent, SurgeryStepCompleteCheckEvent>(OnCheck);
    }

    private void OnValid(Entity<WGSurgeryOrganRoomConditionComponent> ent, ref SurgeryValidEvent args)
    {
        if (!TryComp<HumanoidAppearanceComponent>(args.Body, out var humanoid)
            || !_proto.TryIndex(humanoid.Species, out var species)
            || WGBiotypeRules.Resolve(humanoid.Biotype, species) != WGBiotype.Organic
            || !HasRoomToMake(args.Part))
            args.Cancelled = true;
    }

    private void OnStep(Entity<WGSurgeryOrganRoomStepComponent> ent, ref SurgeryStepEvent args)
    {
        if (!TryComp<BodyPartComponent>(args.Part, out var part))
            return;

        foreach (var slot in AddedSlots(part.PartType))
        {
            _body.TryCreateOrganSlot(args.Part, slot, out _, part);
        }

        Dirty(args.Part, part);
    }

    private void OnCheck(Entity<WGSurgeryOrganRoomStepComponent> ent, ref SurgeryStepCompleteCheckEvent args)
    {
        if (HasRoomToMake(args.Part))
            args.Cancelled = true;
    }

    private bool HasRoomToMake(EntityUid uid)
    {
        if (!TryComp<BodyPartComponent>(uid, out var part))
            return false;

        foreach (var slot in AddedSlots(part.PartType))
        {
            if (!part.Organs.ContainsKey(slot))
                return true;
        }

        return false;
    }

    private IEnumerable<string> AddedSlots(BodyPartType type)
    {
        foreach (var option in _proto.EnumeratePrototypes<WGOrganOptionPrototype>())
        {
            // Adult organs aren't transplanted, and an empty slot would tell of them.
            if (!option.Adult && option.Biotypes.Contains(WGBiotype.Organic) && InnateOrganRules.IsAdded(option.Slot) && (option.Hosts.Count == 0 || option.Hosts.Contains(type)))
                yield return option.Slot;
        }
    }
}
