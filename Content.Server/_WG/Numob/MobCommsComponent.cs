using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>Lets a mob report a hostile to allies out of earshot, by radio or a hivemind, sending only a few.</summary>
[RegisterComponent]
public sealed partial class MobCommsComponent : Component
{
    /// <summary>How the report travels.</summary>
    [DataField]
    public MobCommsKind Kind = MobCommsKind.Radio;

    /// <summary>How far the report reaches allies.</summary>
    [DataField]
    public float Range = 80f;

    /// <summary>
    /// Seconds from the sighting to the report landing. The report is lost if the caller stops fighting.
    /// </summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(1.5);

    /// <summary>Whether a report reaches allies on the caller's own grid however far, as a ship's intercom does.</summary>
    [DataField]
    public bool SameGridUnlimited;

    /// <summary>How many allies one report sends to the spot.</summary>
    [DataField]
    public int Responders = 2;

    /// <summary>Most allies on the net, the caller's group, sent toward one hostile at once, however many reports.</summary>
    [DataField]
    public int NetCap = 4;

    /// <summary>Shortest time between two reports from this mob.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(15);

    /// <summary>How long allies that hear a report but aren't sent stay braced.</summary>
    [DataField]
    public TimeSpan BraceTime = TimeSpan.FromSeconds(20);

    /// <summary>Whether a radio jammer near the caller or a listener blocks the report.</summary>
    [DataField]
    public bool Jammable = true;

    /// <summary>Earliest time of the next report.</summary>
    [ViewVariables]
    public TimeSpan NextReport;

    /// <summary>The report waiting for its delay, if any.</summary>
    [ViewVariables]
    public MobCommsReport? Pending;

    /// <summary>The hostile this mob was sent toward, while it counts against the net cap.</summary>
    [ViewVariables]
    public EntityUid? RespondingTo;

    /// <summary>Until when this mob counts as sent, unless it is still fighting that hostile.</summary>
    [ViewVariables]
    public TimeSpan RespondUntil;

    /// <summary>When this mob last sent a report, for the overlay.</summary>
    [ViewVariables]
    public TimeSpan LastReport;
}

/// <summary>How a mob's report travels.</summary>
public enum MobCommsKind : byte
{
    /// <summary>Across grids on the same map, with a bark and a sound.</summary>
    Radio,

    /// <summary>Only on the caller's grid, silent.</summary>
    Hivemind,
}

/// <summary>A report waiting to land.</summary>
public sealed class MobCommsReport
{
    /// <summary>When the report lands.</summary>
    public TimeSpan At;

    /// <summary>Where the hostile was.</summary>
    public EntityCoordinates Position;

    /// <summary>The hostile seen, if any.</summary>
    public EntityUid? Spotted;

    /// <summary>The attacker to aggro, if any.</summary>
    public EntityUid? Aggro;
}
