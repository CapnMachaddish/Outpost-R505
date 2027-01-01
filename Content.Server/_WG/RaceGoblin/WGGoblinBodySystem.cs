using Content.Shared.ActionBlocker;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Player;

namespace Content.Server._WG.RaceGoblin;

/// <summary>What every goblin ability asks of the body first, and whose body it is.</summary>
public sealed partial class WGGoblinBodySystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedCuffableSystem _cuffs = default!;

    /// <summary>Why a body can't work with its hands now, as a loc id, or null.</summary>
    public string? Refusal(EntityUid uid)
    {
        if (TryComp<CuffableComponent>(uid, out var cuffs) && _cuffs.IsCuffed((uid, cuffs), false))
            return "wg-goblin-cuffed";

        return _mobs.IsAlive(uid) && _blocker.CanComplexInteract(uid) && _blocker.CanInteract(uid, null) ? null : "wg-goblin-not-now";
    }

    /// <summary>The player in a body, so that a wait goes with them into another. A body with nobody in it counts for itself.</summary>
    public string PlayerKey(EntityUid uid)
    {
        return TryComp<ActorComponent>(uid, out var actor) ? actor.PlayerSession.UserId.ToString() : uid.ToString();
    }
}
