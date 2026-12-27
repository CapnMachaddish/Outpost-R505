using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.ActionBlocker;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Shared.Containers;

namespace Content.Server._WG.RaceMoth;

/// <summary>Whether a moth is in a state to use what its body does.</summary>
public sealed partial class WGMothBodySystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    /// <summary>Why the body can do nothing now, as a loc id, or null if it can: awake, on its feet, unbound and out in the open.</summary>
    public string? Refusal(EntityUid uid)
    {
        if (TryComp<CuffableComponent>(uid, out var cuffs) && cuffs.CuffedHandCount > 0)
            return "wg-moth-cuffed";

        if (!_mobState.IsAlive(uid) || !_blocker.CanInteract(uid, null) || _standing.IsDown(uid)
            || HasComp<SleepingComponent>(uid) || HasComp<StunnedComponent>(uid) || HasComp<KnockedDownComponent>(uid)
            || HasComp<WolfmedDownedComponent>(uid) || _container.IsEntityInContainer(uid))
            return "wg-moth-cant";

        return null;
    }
}
