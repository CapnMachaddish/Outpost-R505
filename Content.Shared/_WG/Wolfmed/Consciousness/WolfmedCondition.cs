using Robust.Shared.Serialization;

namespace Content.Shared._WG.Wolfmed.Consciousness;

/// <summary>Functional condition as reported by medical equipment.</summary>
[Serializable, NetSerializable]
public enum WolfmedCondition : byte
{
    Functional,
    Wounded,
    Severe,
    Downed,
    KnockedOut,
    Incapacitated,
    Dying,
    Rebooting,
    Offline,
    Dead,
}

/// <summary>Percent remaining before loss of function, with a separate state for the reason.</summary>
[Serializable, NetSerializable]
public readonly record struct WolfmedReading(
    WolfmedCondition Condition,
    byte Reserve,
    WolfmedCause Cause = WolfmedCause.None,
    WolfmedCauseSource Source = WolfmedCauseSource.None,
    bool Mechanical = false)
{
    /// <summary>Only an unblocked faint is expected to end on its own.</summary>
    public static WolfmedReading Measure(WolfmedConsciousness state, WolfmedCause cause,
        WolfmedCauseFlags blockers, float load, bool mechanical, bool dying, bool rebooting, WolfmedCauseSource source)
    {
        // Zero belongs to loss of function, even when an upright patient has less than half a percent left.
        var reserve = (byte) Math.Clamp(MathF.Round(100f * (1f - load)), 1f, 100f);
        var condition = state switch
        {
            _ when dying => WolfmedCondition.Dying,
            WolfmedConsciousness.Unconscious when WolfmedCauses.IsUnblockedFaint(cause, blockers) => mechanical
                ? WolfmedCondition.Rebooting : WolfmedCondition.KnockedOut,
            WolfmedConsciousness.Unconscious when mechanical => WolfmedCondition.Offline,
            WolfmedConsciousness.Unconscious => WolfmedCondition.Incapacitated,
            _ when rebooting => WolfmedCondition.Rebooting,
            WolfmedConsciousness.Downed => WolfmedCondition.Downed,
            _ when reserve <= 35 => WolfmedCondition.Severe,
            _ when reserve <= 90 => WolfmedCondition.Wounded,
            _ => WolfmedCondition.Functional,
        };

        return new WolfmedReading(condition, state == WolfmedConsciousness.Up && !rebooting && !dying
            ? reserve : (byte) 0, cause, source, mechanical);
    }
}
