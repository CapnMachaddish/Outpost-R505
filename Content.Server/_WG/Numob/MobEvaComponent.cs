using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>
/// Lets a mob breathe where the air is bad: it goes on internals from its suit tank or any breathable tank it carries,
/// swaps a run-down suit tank for a charged one in reach, and comes off internals in good air. Out of air it walks to
/// safe air or a spare tank, and an idle one with a run-down tank fills it at an air supply (the <c>MobEva</c> job).
/// See <see cref="MobEvaSystem"/>; stepping out of air that hurts is <see cref="MobHazardComponent"/>'s.
/// </summary>
[RegisterComponent]
public sealed partial class MobEvaComponent : Component
{
    /// <summary>How often the mob checks its air.</summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(0.5);

    /// <summary>The slot its suit tank hangs in.</summary>
    [DataField]
    public string TankSlot = "suitstorage";

    /// <summary>Tank pressure, in kPa, at or below which the tank counts as run down.</summary>
    [DataField]
    public float ReservePressure = 300f;

    /// <summary>Other gases, in kPa, a mob on internals waits to fall below before it takes them off.</summary>
    [DataField]
    public float CleanAir = 0.5f;

    /// <summary>Other gases, in kPa, above which a mob off internals puts them on.</summary>
    [DataField]
    public float FoulAir = 1f;

    /// <summary>How long internals stay on in good air after the mob got ready for bad air, as before going out.</summary>
    [DataField]
    public TimeSpan KeepOn = TimeSpan.FromSeconds(5);

    /// <summary>How long before looking again for a spare tank when none was found, or none was in reach.</summary>
    [DataField]
    public TimeSpan SearchBackoff = TimeSpan.FromSeconds(10);

    /// <summary>How long before looking again when a spare tank was seen but out of reach.</summary>
    [DataField]
    public TimeSpan ReachBackoff = TimeSpan.FromSeconds(1);

    /// <summary>Tank pressure, in kPa, below which an idle mob in safe air goes to fill its tank.</summary>
    [DataField]
    public float RefillBelow = 600f;

    /// <summary>What a tank is filled to at an air supply: ten atmospheres, as a filled tank comes.</summary>
    [DataField]
    public float RefillPressure = 1013.25f;

    /// <summary>Foul gases, in kPa, above which an air supply's spot is not walked to.</summary>
    [DataField]
    public float SupplyFoulAir = 1f;

    /// <summary>Most tiles searched outward for safe air.</summary>
    [DataField]
    public int SafeAirRange = 48;

    /// <summary>How long a walk for air may take before it is given up.</summary>
    [DataField]
    public TimeSpan ErrandTime = TimeSpan.FromSeconds(90);

    /// <summary>How long before looking again for safe air or a spare tank.</summary>
    [DataField]
    public TimeSpan SafetySearchGap = TimeSpan.FromSeconds(15);

    /// <summary>How long before an idle mob looks again for an air supply.</summary>
    [DataField]
    public TimeSpan RefillSearchGap = TimeSpan.FromSeconds(30);

    /// <summary>When the mob next checks its air.</summary>
    [ViewVariables]
    public TimeSpan NextCheck;

    /// <summary>Internals stay on in good air until this time.</summary>
    [ViewVariables]
    public TimeSpan PreparedUntil;

    /// <summary>Whether internals were working at the last check, for the trace.</summary>
    [ViewVariables]
    public bool InternalsWere;

    /// <summary>What last connected the tank, for the trace.</summary>
    [ViewVariables]
    public string ConnectedBy = string.Empty;

    /// <summary>When the mob may next look for a spare tank.</summary>
    [ViewVariables]
    public TimeSpan NextTankSearch;

    /// <summary>The walk for air under way.</summary>
    [ViewVariables]
    public MobEvaStage Errand;

    /// <summary>Where a walk to safe air goes.</summary>
    [ViewVariables]
    public EntityCoordinates Destination;

    /// <summary>The spare tank or air supply walked to.</summary>
    [ViewVariables]
    public EntityUid? Source;

    /// <summary>When the walk is given up.</summary>
    [ViewVariables]
    public TimeSpan ErrandUntil;

    /// <summary>Counts the walks begun, so a plan made for an earlier one fails.</summary>
    [ViewVariables]
    public int ErrandRevision;

    /// <summary>When the mob may next look for safe air or a spare tank.</summary>
    [ViewVariables]
    public TimeSpan NextSafetySearch;

    /// <summary>When the mob may next look for an air supply.</summary>
    [ViewVariables]
    public TimeSpan NextRefillSearch;
}

/// <summary>The steps of the <c>MobEva</c> job: the walks a mob makes for air.</summary>
public enum MobEvaStage : byte
{
    /// <summary>No walk under way.</summary>
    None,

    /// <summary>Out of air: walking to the nearest tile it can breathe on.</summary>
    SafeAir,

    /// <summary>Walking to a spare tank to swap for its run-down one.</summary>
    Spare,

    /// <summary>Idle in safe air: walking to an air supply to fill its tank.</summary>
    Refill,
}

/// <summary>
/// Raised on a mob with <see cref="MobEvaComponent"/> each air check, before numob sees to its internals, so a module
/// can dress it, top its tank up or send it to air of its own choosing. <see cref="Safe"/> counts the mob's immunity;
/// <see cref="Breathable"/> is the air alone.
/// </summary>
[ByRefEvent]
public readonly record struct MobEvaCheckEvent(bool Safe, bool Breathable);

/// <summary>Raised on an idle mob before it looks for an air supply to fill its tank. Cancel to keep it at its post.</summary>
[ByRefEvent]
public record struct MobEvaRefillAttemptEvent(bool Cancelled = false);

/// <summary>
/// Raised on a mob for each spare tank or air supply it weighs walking to, so a module can keep it to its own. Cancel
/// to pass the source over.
/// </summary>
[ByRefEvent]
public record struct MobEvaSourceEvent(EntityUid Source, MobEvaStage Stage, bool Cancelled = false);
