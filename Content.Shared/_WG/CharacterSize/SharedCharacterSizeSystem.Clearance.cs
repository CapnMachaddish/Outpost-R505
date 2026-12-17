using System.Linq;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.Roofs;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.Popups;
using Robust.Shared.GameStates;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.CharacterSize;

/// <summary>Furniture designed for large occupants.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGReinforcedFurnitureComponent : Component;

/// <summary>A fragile seat that refuses heavy occupants.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGCloseSeatComponent : Component
{
    /// <summary>Maximum occupant mass. Zero leaves it unrestricted.</summary>
    [DataField]
    public float MassLimit;
}

public sealed partial class SharedCharacterSizeSystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private WGEnclosureSystem _rooms = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <summary>Reject an overloaded seat before the buckle system releases the current one.</summary>
    public bool CanSit(EntityUid occupant, EntityUid seat, EntityUid? user, bool popup)
    {
        if (!TryComp<WGCloseSeatComponent>(seat, out var limit) || limit.MassLimit <= 0f
            || HasComp<WGReinforcedFurnitureComponent>(seat) || !_cfg.GetCVar(CharacterSizeCVars.Clearance)
            || !TryComp<PhysicsComponent>(occupant, out var body) || body.FixturesMass <= limit.MassLimit)
            return true;

        if (popup && user is { } actor)
            _popup.PopupClient(Loc.GetString("wg-size-fragile"), seat, actor);
        return false;
    }

    /// <summary>Compare the target and examiner even when only the examiner has a custom size.</summary>
    public void Examine(ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var target = _shape.Metrics(args.Examined);
        if (target.Category != SizeCategory.Average)
            args.PushText(Loc.GetString("wg-size-examine", ("build", _shape.BuildName(target.Category))));

        if (args.Examiner != args.Examined && HasComp<HumanoidAppearanceComponent>(args.Examiner)
            && target.HeightDescription(_shape.Metrics(args.Examiner)) is { } description)
            args.PushText(Loc.GetString(description));
    }

    /// <summary>New height costs apply under a roof only. Bulk costs are independent of location.</summary>
    public float IndoorPenalty(EntityUid uid)
    {
        var penalty = _shape.Metrics(uid).HeadroomPenalty;
        return penalty > 0 && _cfg.GetCVar(CharacterSizeCVars.Clearance) && _rooms.Indoors(uid) ? penalty : 0f;
    }

    /// <summary>Medical beds and oversized furniture always grant full rest.</summary>
    public float RestFactor(EntityUid uid, EntityUid bed)
    {
        var penalty = IndoorPenalty(uid);
        if (penalty == 0f || HasComp<WGReinforcedFurnitureComponent>(bed) || HasComp<WGMedicalBedComponent>(bed)
            || MetaData(bed).EntityPrototype is not { } prototype)
            return 1f;

        // HealOnBuckle also runs on stasis machines, chairs and nests.
        return _prototypes.EnumerateParents(prototype, includeSelf: true).Any(p => p.ID == "Bed")
            ? 1f - 0.3f * penalty : 1f;
    }
}
