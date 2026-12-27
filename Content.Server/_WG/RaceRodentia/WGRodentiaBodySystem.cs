using Content.Server.Nutrition.Components;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;

namespace Content.Server._WG.RaceRodentia;

/// <summary>Whether a Rodentia's body is free to do what a Rodentia does.</summary>
public sealed partial class WGRodentiaBodySystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    private static readonly string[] FaceSlots = { "mask", "head" };

    /// <summary>
    /// Whether it is awake, uncuffed and up, telling it why not if asked to. <paramref name="mouth"/> also wants nothing
    /// worn over its mouth.
    /// </summary>
    public bool CanAct(EntityUid uid, bool popup = true, bool mouth = false)
    {
        var refusal = Refusal(uid) ?? (mouth && IsMouthCovered(uid) ? "wg-rodentia-refuse-mask" : null);
        if (refusal == null)
            return true;

        if (popup)
            _popup.PopupEntity(Loc.GetString(refusal), uid, uid);
        return false;
    }

    private string? Refusal(EntityUid uid)
    {
        if (!_mobState.IsAlive(uid) || HasComp<SleepingComponent>(uid))
            return "wg-rodentia-refuse-out";

        if (TryComp<CuffableComponent>(uid, out var cuffs) && !cuffs.CanStillInteract)
            return "wg-rodentia-refuse-cuffed";

        return _standing.IsDown(uid) ? "wg-rodentia-refuse-down" : null;
    }

    private bool IsMouthCovered(EntityUid uid)
    {
        foreach (var slot in FaceSlots)
        {
            if (_inventory.TryGetSlotEntity(uid, slot, out var worn) && TryComp<IngestionBlockerComponent>(worn, out var blocker) && blocker.Enabled)
                return true;
        }

        return false;
    }
}
