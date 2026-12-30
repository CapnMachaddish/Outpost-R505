using Content.Shared._Goobstation.ChronoLegionnaire.Components;
using Content.Shared._Starlight.Actions.Stasis;
using Content.Shared._WG.MappingMode;
using Content.Shared.Administration;
using Content.Shared.Bed.Sleep;
using Content.Shared.Emoting;
using Content.Shared.Ghost;
using Content.Shared.Puppet;

namespace Content.Server._WG.Subtle;

public sealed partial class SubtleSystem
{
    /// <summary>
    /// Whether the body can send a subtle emote: whenever it can emote, and also while asleep or knocked out, as long as
    /// nothing but the sleep blocks its emotes (#1538).
    /// </summary>
    public bool CanSubtle(EntityUid uid)
    {
        if (_actionBlocker.CanEmote(uid))
            return true;

        // Mirrors every EmoteAttemptEvent handler but SleepingSystem's; a new emote blocker must be added here too.
        return HasComp<SleepingComponent>(uid)
            && CompOrNull<EmotingComponent>(uid) is { Enabled: true }
            && !_mobState.IsIncapacitated(uid)
            && CompOrNull<AdminFrozenComponent>(uid) is not { Muted: true }
            && CompOrNull<StasisFrozenComponent>(uid) is not { Muted: true }
            && CompOrNull<GhostComponent>(uid) is not { CanGhostInteract: false }
            && !HasComp<InsideStasisComponent>(uid)
            && !HasComp<VentriloquistPuppetComponent>(uid)
            && !HasComp<WGMappingObserverComponent>(uid);
    }
}
