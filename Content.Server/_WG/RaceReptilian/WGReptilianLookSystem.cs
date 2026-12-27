using Content.Server.Atmos.Components;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Inventory;

namespace Content.Server._WG.RaceReptilian;

/// <summary>
/// Whether others may be told what only a lizard's body shows, so that examining someone in disguise doesn't give away
/// their race.
/// </summary>
public sealed partial class WGReptilianLookSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;

    /// <summary>Whether the body's identity, and with it the skin of its face, is in the open.</summary>
    public bool ShowsFace(EntityUid uid)
    {
        return !See(uid).Cancelled;
    }

    /// <summary>Whether its identity is in the open and its eyes are uncovered.</summary>
    public bool ShowsEyes(EntityUid uid)
    {
        var see = See(uid);
        return !see.Cancelled && (see.TotalCoverage & IdentityBlockerCoverage.EYES) == 0;
    }

    /// <summary>Whether its identity is in the open and no sealed suit or tail cover hides where the tail grows.</summary>
    public bool ShowsTailBase(EntityUid uid)
    {
        if (!ShowsFace(uid) ||
            _inventory.TryGetSlotEntity(uid, "outerClothing", out var suit) && HasComp<PressureProtectionComponent>(suit))
            return false;

        return !TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) ||
               !humanoid.HiddenLayers.ContainsKey(HumanoidVisualLayers.Tail);
    }

    private SeeIdentityAttemptEvent See(EntityUid uid)
    {
        var see = new SeeIdentityAttemptEvent();
        RaiseLocalEvent(uid, see);
        return see;
    }
}
