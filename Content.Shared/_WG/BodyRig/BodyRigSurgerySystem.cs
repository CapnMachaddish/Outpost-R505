using System.Linq;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Conditions;
using Content.Shared._Shitmed.Medical.Surgery.Steps;
using Content.Shared._Shitmed.Medical.Surgery.Steps.Parts;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;

namespace Content.Shared._WG.BodyRig;

/// <summary>When a custom body's limbs can be reattached and how far along it is. The server does the attaching.</summary>
public sealed partial class BodyRigSurgerySystem : EntitySystem
{
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedSurgerySystem _surgery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BodyRigReattachConditionComponent, SurgeryValidEvent>(OnValid);
        SubscribeLocalEvent<BodyRigNotCoreConditionComponent, SurgeryValidEvent>(OnNotCoreValid);
        SubscribeLocalEvent<BodyRigReattachStepComponent, SurgeryCanPerformStepEvent>(OnCanReattach);
        SubscribeLocalEvent<BodyRigReattachStepComponent, SurgeryStepCompleteCheckEvent>(OnReattachCheck);
        SubscribeLocalEvent<BodyRigAffixStepComponent, SurgeryStepCompleteCheckEvent>(OnAffixCheck);
    }

    private void OnValid(Entity<BodyRigReattachConditionComponent> ent, ref SurgeryValidEvent args)
    {
        if (Loose(args.Part).Any())
            return;

        if (!TryComp<BodyRigSocketsComponent>(args.Part, out var sockets)
            || sockets.Open.Count == 0
            || _surgery.WgStumpBlocksAttachment(args.Part))
        {
            args.Cancelled = true;
        }
    }

    private void OnNotCoreValid(Entity<BodyRigNotCoreConditionComponent> ent, ref SurgeryValidEvent args)
    {
        if (TryComp<BodyRigSocketsComponent>(args.Part, out var sockets) && sockets.Core)
            args.Cancelled = true;
    }

    /// <summary>Refuses a limb the body has no place for before the surgeon spends time on it.</summary>
    private void OnCanReattach(Entity<BodyRigReattachStepComponent> ent, ref SurgeryCanPerformStepEvent args)
    {
        if (args.Invalid != StepInvalidReason.None)
            return;

        var limbs = args.Tools.Select(CompOrNull<BodyPartComponent>).OfType<BodyPartComponent>().ToList();
        if (limbs.Count == 0)
            return;

        var missing = new List<BodyRigSocket>();
        foreach (var (part, _) in _body.GetBodyChildren(args.Body))
        {
            if (!TryComp<BodyRigSocketsComponent>(part, out var sockets))
                continue;

            if (sockets.Open.Any(socket => limbs.Any(socket.Takes)))
                return;

            missing.AddRange(sockets.Open);
        }

        args.Invalid = StepInvalidReason.MissingTool;
        args.Popup = Misfit(missing);
    }

    private void OnReattachCheck(Entity<BodyRigReattachStepComponent> ent, ref SurgeryStepCompleteCheckEvent args)
    {
        if (!Loose(args.Part).Any())
            args.Cancelled = true;
    }

    private void OnAffixCheck(Entity<BodyRigAffixStepComponent> ent, ref SurgeryStepCompleteCheckEvent args)
    {
        if (Loose(args.Part).Any())
            args.Cancelled = true;
    }

    /// <summary>What a surgery is called on a part: the reattach one names the limbs that go back on it.</summary>
    public string SurgeryName(EntityUid surgery, EntityUid? part, string name)
    {
        return HasComp<BodyRigReattachConditionComponent>(surgery)
               && TryComp<BodyRigSocketsComponent>(part, out var sockets)
               && sockets.Open.Count > 0
            ? Loc.GetString("wg-body-rig-surgery-missing", ("surgery", name), ("limbs", Describe(sockets.Open)))
            : name;
    }

    /// <summary>Says that a limb fits in none of the places, and what would.</summary>
    public string Misfit(List<BodyRigSocket> missing)
    {
        return missing.Count == 0
            ? Loc.GetString("wg-body-rig-surgery-misfit")
            : Loc.GetString("wg-body-rig-surgery-misfit-missing", ("limbs", Describe(missing)));
    }

    private string Describe(List<BodyRigSocket> missing)
    {
        return string.Join(", ", missing.Select(socket =>
        {
            var kind = Loc.GetString("wg-body-rig-limb-kind",
                ("side", socket.Side.ToString().ToLowerInvariant()),
                ("kind", socket.Type.ToString().ToLowerInvariant()));
            return string.Equals(kind, socket.Name, StringComparison.CurrentCultureIgnoreCase)
                ? socket.Name
                : Loc.GetString("wg-body-rig-limb", ("name", socket.Name), ("kind", kind));
        }));
    }

    /// <summary>The limbs put on a part that are yet to be sealed to it.</summary>
    public IEnumerable<Entity<BodyPartComponent>> Loose(EntityUid part)
    {
        foreach (var (limb, comp) in _body.GetBodyPartChildren(part))
        {
            if (HasComp<BodyPartReattachedComponent>(limb) && _body.GetParentPartOrNull(limb) == part)
                yield return (limb, comp);
        }
    }
}
