using System.Linq;
using Content.Shared._Shitmed.Medical.Surgery.Conditions;
using Content.Shared._Shitmed.Medical.Surgery.Steps;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.Surgery;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Systems;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>A surgery for a part with a damaged organ in it that bodies don't have by themselves.</summary>
[RegisterComponent]
public sealed partial class WGSurgeryHurtOrgansConditionComponent : Component
{
    /// <summary>Whether it is for a chassis, or for flesh.</summary>
    [DataField]
    public bool Mechanical;
}

/// <summary>A step that mends every such organ in the part, and is done once they are whole.</summary>
[RegisterComponent]
public sealed partial class WGSurgeryMendOrgansStepComponent : Component
{
    /// <summary>Health each gets back every time.</summary>
    [DataField]
    public float Amount = 5f;
}

/// <summary>A module that can be welded whole while it is out of a body.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGWeldableModuleComponent : Component
{
    /// <summary>Health one weld gives back.</summary>
    [DataField]
    public float Repair = 5f;

    /// <summary>Seconds one weld takes.</summary>
    [DataField]
    public float WeldTime = 3f;
}

/// <summary>A weld on a loose module has finished.</summary>
[Serializable, NetSerializable]
public sealed partial class WGModuleWeldDoAfterEvent : SimpleDoAfterEvent;

/// <summary>When added organs and modules can be mended, and when that is done. The server mends them.</summary>
public sealed partial class OrganMendSurgerySystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private WolfmedSurgeryConditionSystem _conditions = default!;
    [Dependency] private WolfmedWoundTraitSystem _traits = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSurgeryHurtOrgansConditionComponent, SurgeryValidEvent>(OnValid);
        SubscribeLocalEvent<WGSurgeryMendOrgansStepComponent, SurgeryStepCompleteCheckEvent>(OnCheck);
    }

    private void OnValid(Entity<WGSurgeryHurtOrgansConditionComponent> ent, ref SurgeryValidEvent args)
    {
        if (_traits.IsMechanical(args.Part) != ent.Comp.Mechanical)
        {
            args.Cancelled = true;
            return;
        }

        // One that was begun stays listed until its closing step.
        if (_conditions.InProgress(args.Part, ent)
            || ent.Comp.Mechanical && HasComp<WolfmedServicePanelOpenComponent>(args.Part) && AddedOrgans(args.Part).Count > 0)
            return;

        if (!Hurt(args.Part))
            args.Cancelled = true;
    }

    private void OnCheck(Entity<WGSurgeryMendOrgansStepComponent> ent, ref SurgeryStepCompleteCheckEvent args)
    {
        if (Hurt(args.Part))
            args.Cancelled = true;
    }

    private bool Hurt(EntityUid part) => AddedOrgans(part).Any(organ => organ.Comp.Health < organ.Comp.MaxHealth);

    /// <summary>The organs in a part that bodies don't have by themselves. Adult ones are left out, so that a surgery doesn't tell of them.</summary>
    public List<Entity<WolfmedOrganComponent>> AddedOrgans(EntityUid part)
    {
        var organs = new List<Entity<WolfmedOrganComponent>>();
        foreach (var (uid, organ) in _body.GetPartOrgans(part))
        {
            if (InnateOrganRules.IsAdded(organ.SlotId) && !IsAdult(organ.SlotId) && TryComp<WolfmedOrganComponent>(uid, out var health))
                organs.Add((uid, health));
        }

        return organs;
    }

    private bool IsAdult(string slot)
    {
        return _proto.EnumeratePrototypes<WGOrganOptionPrototype>().Any(option => option.Slot == slot && option.Adult);
    }
}
