using Content.Shared._WG.RaceHuman.Jobs;
using Content.Shared.Alert;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.RaceHuman.Rhythm;

/// <summary>Makes each timed job quicker than the last while its owner keeps to one kind, in place of their hands' flat bonus.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(WGWorkRhythmSystem))]
public sealed partial class WGWorkRhythmComponent : Component
{
    /// <summary>How much shorter a job is with both hands and no rhythm.</summary>
    [DataField]
    public float FirstBonus = 0.15f;

    /// <summary>How much shorter each job done in a row makes the next one.</summary>
    [DataField]
    public float StepBonus = 0.04f;

    /// <summary>How many jobs in a row count.</summary>
    [DataField]
    public int MaxSteps = 3;

    /// <summary>How long the rhythm lasts without that kind of job.</summary>
    [DataField]
    public TimeSpan Window = TimeSpan.FromSeconds(60);

    /// <summary>The flat multiplier of the hands this replaces. A hand with any other, such as a cybernetic one, keeps its own.</summary>
    [DataField]
    public float HandMultiplier = 0.9f;

    /// <summary>How much damage in one hit ends the rhythm.</summary>
    [DataField]
    public FixedPoint2 HurtThreshold = 1;

    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGWorkRhythm";

    /// <summary>The kind of job done last.</summary>
    [DataField, AutoNetworkedField]
    public ProtoId<WGJobKindPrototype>? Kind;

    /// <summary>How many of that kind were done in a row, up to <see cref="MaxSteps"/>.</summary>
    [DataField, AutoNetworkedField]
    public int Steps;

    /// <summary>When the rhythm runs out.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    /// <summary>The job under way that holds the rhythm open, if any.</summary>
    [DataField, AutoNetworkedField]
    public ushort? Job;

    /// <summary>When the rhythm ran out before that job began. A cancelled job goes back to it.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan UntilBeforeJob;
}
