using Content.Server.Carrying;
using Content.Shared.Humanoid;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;

namespace Content.Server.Salvage;

public sealed partial class FultonSystem
{
    [Dependency] private CarryingSystem _wgCarrying = default!;
    [Dependency] private SharedPopupSystem _wgPopup = default!;
    [Dependency] private PullingSystem _wgPulling = default!;

    /// <summary>
    /// Readies something for the lift. False for a person who has come to or been freed since the fulton went on, who
    /// stays behind. Anyone else is let go of by whoever is carrying or pulling them, and lets go of what they pull; a
    /// seat or bed lets go by itself.
    /// </summary>
    private bool WgPrepareLift(EntityUid uid)
    {
        if (WgRefusal(uid) != null)
        {
            _wgPopup.PopupEntity(Loc.GetString("wg-fulton-came-loose"), uid, PopupType.Medium);
            return false;
        }

        if (!HasComp<HumanoidAppearanceComponent>(uid))
            return true;

        if (TryComp<BeingCarriedComponent>(uid, out var carried))
            _wgCarrying.DropCarried(carried.Carrier, uid);

        if (TryComp<PullableComponent>(uid, out var pullable) && pullable.BeingPulled)
            _wgPulling.TryStopPull(uid, pullable);

        if (TryComp<PullerComponent>(uid, out var puller)
            && puller.Pulling is { } pulled
            && TryComp<PullableComponent>(pulled, out var pulledComp))
            _wgPulling.TryStopPull(pulled, pulledComp);

        return true;
    }
}
