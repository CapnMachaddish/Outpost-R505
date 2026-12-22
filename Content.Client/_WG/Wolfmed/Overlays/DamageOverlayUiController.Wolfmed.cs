using Content.Shared._Onyx.Wounds;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Timing;

namespace Content.Client.UserInterface.Systems.DamageOverlays;

public sealed partial class DamageOverlayUiController
{
    /// <summary>The mob state the overlay last drew for.</summary>
    public MobState DrawnState => _overlay.State;

    /// <summary>
    /// Redraws the overlay when the local body's mob state has moved on without a damage change. Consciousness sets
    /// a wound host's state on the server only, which raises no MobStateChangedEvent here, so a body that healed
    /// before it woke up kept its critical tunnel vision.
    /// </summary>
    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_playerManager.LocalEntity is { } local &&
            EntityManager.TryGetComponent(local, out MobStateComponent? mobState) &&
            mobState.CurrentState != _overlay.State)
            UpdateOverlays(local, mobState);
    }

    /// <summary>True when Wolfmed's pain level, not brute damage, drives the vignette for this entity.</summary>
    private bool WolfmedPainOwnsVignette(EntityUid entity) => EntityManager.HasComponent<PainComponent>(entity);
}
