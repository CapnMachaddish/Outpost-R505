using System.Linq;
using Content.Server.Administration.Logs;
using Content.Shared._Goobstation.Autosurgeon;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._WG.Augments;
using Content.Shared.Body.Part;
using Content.Shared.Database;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Augments;

/// <summary>
/// Taking an upgrade augment out of a torso or head by surgery. It comes out sealed in its autosurgeon, spent, which
/// keeps the paid mark the part carried: it sells as loot like a severed part, and the character it was taken from is
/// told, as when a limb carrying their cyberware is cut off.
/// </summary>
public sealed partial class WGAugmentSystem
{
    [Dependency] private IAdminLogManager _extractLog = default!;
    [Dependency] private SharedPopupSystem _extractPopup = default!;
    [Dependency] private WGAugmentExtractionSystem _extraction = default!;

    private void InitializeExtract()
    {
        SubscribeLocalEvent<WGAugmentExtractStepComponent, SurgeryStepEvent>(OnExtractStep);
    }

    private void OnExtractStep(Entity<WGAugmentExtractStepComponent> ent, ref SurgeryStepEvent args)
    {
        if (Extract(args.Part, args.User) is not { } spent)
            return;

        _extractPopup.PopupEntity(Loc.GetString("wg-augments-extracted-surgeon", ("item", spent)), args.Body, args.User);
        _extractLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(args.User):player} took {ToPrettyString(spent)} out of {ToPrettyString(args.Body):player} by surgery");
    }

    /// <summary>
    /// Takes one upgrade augment out of a torso or head, a paid-for one first, and returns its spent autosurgeon,
    /// in the surgeon's hands if they are free. Null if the part carries none.
    /// </summary>
    internal EntityUid? Extract(EntityUid part, EntityUid surgeon)
    {
        if (!TryComp<BodyPartComponent>(part, out var partComp))
            return null;

        var upgrades = _extraction.Upgrades(part);
        if (upgrades.Count == 0)
            return null;

        TryComp<WGAugmentPaidComponent>(part, out var paid);
        var (augment, autosurgeon) = upgrades
            .OrderBy(u => paid?.Augments.ContainsKey(u.Augment.ID) == true ? 0 : 1)
            .First();

        var body = partComp.Body;
        _extraction.Remove((part, partComp), autosurgeon);

        var spent = SpawnAttachedTo(augment.Autosurgeon!.Value.Id,Transform(surgeon).Coordinates);
        if (TryComp<AutoSurgeonComponent>(spent, out var spentComp))
        {
            spentComp.Used = true;
            Dirty(spent, spentComp);
        }

        if (paid != null && paid.Augments.Remove(augment.ID, out var mark))
        {
            EnsureComp<WGAugmentPaidComponent>(spent).Augments[augment.ID] = mark;
            if (paid.Augments.Count == 0)
                RemComp<WGAugmentPaidComponent>(part);

            if (mark.Owner is { } owner && mark.Body == body)
                WarnSevered(owner, new HashSet<ProtoId<WGAugmentPrototype>> { augment.ID }, "wg-augments-extracted");
        }

        _hands.PickupOrDrop(surgeon, spent);
        return spent;
    }
}
