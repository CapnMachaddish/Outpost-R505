using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDwarf;

/// <summary>A body that can see one building, mining or repair job through whatever hits it.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGHeelsInComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionHeelsIn";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>The wait between uses, from when a job starts.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromMinutes(2);

    /// <summary>How long it waits for a job before it lets go again, at no cost.</summary>
    [DataField]
    public TimeSpan WaitForJob = TimeSpan.FromSeconds(30);

    /// <summary>How long after giving up no other job can be started.</summary>
    [DataField]
    public TimeSpan GiveUpWait = TimeSpan.FromSeconds(20);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUse;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NoJobsUntil;
}

/// <summary>On a <see cref="WGHeelsInComponent"/> body while it waits for a job, does one or has just given one up.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGHeelsInActiveComponent : Component
{
    /// <summary>When it began to wait for a job, or null once it has one or has given up.</summary>
    [ViewVariables, AutoPausedField]
    public TimeSpan? WaitingSince;

    /// <summary>The do-after it is seeing through.</summary>
    [ViewVariables]
    public ushort? Job;

    /// <summary>Until when a shove or a hit's push doesn't slide it off the spot.</summary>
    [ViewVariables, AutoPausedField]
    public TimeSpan HoldUntil;

    /// <summary>The tick of the last shove, in which it keeps hold of what is in its hand.</summary>
    [ViewVariables]
    public GameTick ShovedAt;

    /// <summary>The tick in which a blow or a shot is about to throw it back.</summary>
    [ViewVariables]
    public GameTick HitThrowAt;

    /// <summary>A hit has thrown it back, which it stands up to.</summary>
    [ViewVariables]
    public bool StopThrow;

    /// <summary>Something stronger than a hit has thrown it, which ends the job.</summary>
    [ViewVariables]
    public bool ThrownOff;
}
