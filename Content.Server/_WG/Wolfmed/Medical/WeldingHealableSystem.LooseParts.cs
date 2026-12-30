using Content.Server._EinsteinEngines.Silicon.WeldingHealing;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Interaction;

namespace Content.Server._EinsteinEngines.Silicon.WeldingHealable;

// A repair tool on a chassis part that is off its body: in the other hand, on a table or on the floor.
public sealed partial class WeldingHealableSystem
{
    [Dependency] private WolfmedDamageableSystem _repairDamage = default!;
    [Dependency] private WolfmedWoundTraitSystem _repairTraits = default!;

    private void InitializeLoosePartRepair()
    {
        SubscribeLocalEvent<WoundableComponent, InteractUsingEvent>(OnLoosePartRepair, before: [typeof(FlammableSystem)]);
        SubscribeLocalEvent<WoundableComponent, WoundRepairFinishedEvent>(OnLoosePartRepairFinished);
    }

    private void OnLoosePartRepair(Entity<WoundableComponent> part, ref InteractUsingEvent args)
    {
        if (args.Handled || !IsLooseMechanicalPart(part) ||
            !TryComp(args.Used, out WeldingHealingComponent? healing) ||
            !CanUseRepairTool(part, args.User, args.Used, healing))
            return;

        if (NeedsRepair(part, healing))
        {
            args.Handled = StartWoundRepair(part, part, args.User, args.Used, healing, healing.DoAfterDelay);
            return;
        }

        var line = _repairEmbedded.GetEmbeddedWound(part.Owner) != null ? "wolfmed-repair-embedded" : "wolfmed-repair-nothing";
        _popup.PopupEntity(Loc.GetString(line, ("target", part.Owner), ("tool", args.Used)), part, args.User);
        args.Handled = true;
    }

    private void OnLoosePartRepairFinished(Entity<WoundableComponent> part, ref WoundRepairFinishedEvent args)
    {
        // The part may have been put back on a body, or mended by someone else, during the do-after.
        if (args.Cancelled || args.Handled || args.Used is not { } tool || !IsLooseMechanicalPart(part) ||
            !TryComp(tool, out WeldingHealingComponent? healing) || !_repairToggle.IsActivated(tool) ||
            !CanUseRepairTool(part, args.User, tool, healing) || !NeedsRepair(part, healing))
            return;

        args.Handled = true;
        var progressed = ApplyLooseRepairPass(part, tool, healing, args.User);
        if (TryComp(tool, out WolfmedRepairSoundComponent? sound))
            _repairAudio.PlayPvs(sound.EndSound, part);

        var unfinished = NeedsRepair(part, healing);
        var usable = CanUseRepairTool(part, args.User, tool, healing);
        if (progressed && unfinished && usable &&
            StartWoundRepair(part, part, args.User, tool, healing, args.Delay))
            return;

        var line = !progressed ? "wolfmed-repair-no-progress"
            : unfinished && !usable ? "wolfmed-repair-fuel"
            : "comp-repairable-repair";
        _popup.PopupEntity(Loc.GetString(line, ("target", part.Owner), ("tool", tool)), part, args.User);
    }

    /// <summary>Whether this is a chassis part that is off its body.</summary>
    private bool IsLooseMechanicalPart(Entity<WoundableComponent> part) =>
        TryComp(part, out BodyPartComponent? bodyPart) && bodyPart.Body == null &&
        _repairTraits.IsMechanical(part.AsNullable());

    /// <summary>One pass on a part with no body to route the healing through; it mends what a pass on an attached part does.</summary>
    private bool ApplyLooseRepairPass(Entity<WoundableComponent> part, EntityUid tool, WeldingHealingComponent healing,
        EntityUid user)
    {
        var before = RepairSignature(part);
        if (_repairDamage.TryChangeDamage(part.Owner, healing.Damage, out var applied, ignoreResistances: true,
                interruptsDoAfters: false, origin: user, ignoreGlobalModifiers: true))
        {
            var healed = new PartDamageAppliedEvent(part, part, applied, true, user);
            _repairWounds.HandlePartDamageApplied(part, ref healed);
        }

        if (RepairSignature(part) == before)
            _repairWounds.TryHealWounds(part.AsNullable(), healing.Damage);

        if (RepairSignature(part) == before)
            return false;

        SpendRepairFuel(tool, healing);
        return true;
    }
}