using Content.Server._WG.WolfChem.DrowsyNaps;
using Content.Server.Carrying;
using Content.Shared._WG.RMCCore.Stun;
using Content.Shared.Bed.Sleep;
using Content.Shared.StatusEffect;
using Robust.Shared.Prototypes;

namespace Content.Server.Drowsiness;

public sealed partial class DrowsinessSystem
{
    [Dependency] private SleepingSystem _sleeping = default!;

    /// <summary>The timed statuses that hold a body with the components waking takes off.</summary>
    private static readonly ProtoId<StatusEffectPrototype>[] HoldingStatuses = { "Stun", "KnockedDown" };

    private void InitializeNaps()
    {
        SubscribeLocalEvent<WGDrowsyNapComponent, StatusEffectAddedEvent>(OnNapTakenOver);
    }

    /// <summary>One drowsy nap. A body it put to sleep wakes by itself when the nap ends.</summary>
    private void Nap(EntityUid uid, TimeSpan duration)
    {
        // Somebody already asleep when this starts stays asleep after it.
        var ours = TryComp<WGDrowsyNapComponent>(uid, out var nap) || !HasComp<SleepingComponent>(uid);

        // Falling asleep ends a running stun or knockdown, so note first when it would have run out. A nap on top of
        // one still waiting to wake keeps the later time.
        var heldUntil = nap?.HeldUntil ?? TimeSpan.Zero;
        foreach (var status in HoldingStatuses)
        {
            if (_statusEffects.TryGetTime(uid, status, out var time) && time.Value.Item2 > heldUntil)
                heldUntil = time.Value.Item2;
        }

        if (_statusEffects.TryAddStatusEffect<ForcedSleepingComponent>(uid, SleepKey, duration, false) && ours)
            EnsureComp<WGDrowsyNapComponent>(uid).HeldUntil = heldUntil;
    }

    // Anything else forcing sleep, as anaesthetic and N2O do, takes the nap over, and theirs ends as it always has.
    private void OnNapTakenOver(EntityUid uid, WGDrowsyNapComponent component, StatusEffectAddedEvent args)
    {
        if (args.Key == SleepKey.Id)
            RemComp<WGDrowsyNapComponent>(uid);
    }

    private void EndNaps()
    {
        var query = EntityQueryEnumerator<WGDrowsyNapComponent>();
        while (query.MoveNext(out var uid, out var nap))
        {
            // Somebody else may have woken them while the wake waited, and then the nap has nothing left to do.
            if (HasComp<ForcedSleepingComponent>(uid) || HasComp<SleepingComponent>(uid) && HeldDown(uid, nap))
                continue;

            RemCompDeferred<WGDrowsyNapComponent>(uid);
            _sleeping.TryWaking(uid);
        }
    }

    /// <summary>A knockout, stun, knockdown or carry still needs what waking would take off, so the wake waits.</summary>
    private bool HeldDown(EntityUid uid, WGDrowsyNapComponent nap)
    {
        if (_timing.CurTime < nap.HeldUntil || HasComp<RMCUnconsciousComponent>(uid) || HasComp<BeingCarriedComponent>(uid))
            return true;

        foreach (var status in HoldingStatuses)
        {
            if (_statusEffects.HasStatusEffect(uid, status))
                return true;
        }

        return false;
    }
}
