using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>Per-actor progress through ordered phases. Later eligible phases supersede earlier ones.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class MobPatternComponent : Component
{
    /// <summary>Phase zero is the default. Transitions only move forward within an encounter.</summary>
    [DataField(required: true)]
    public List<MobPatternPhase> Phases = new();

    [DataField] public TimeSpan ResetAfter = TimeSpan.FromSeconds(20);
    [AutoPausedField] public TimeSpan LastContact;
    [AutoPausedField] public TimeSpan? ExecuteAt;
    [ViewVariables] public EntProtoId? Pending;
    [ViewVariables] public int Phase;
    [ViewVariables] public int Step;
    [ViewVariables] public EntityUid? Target;
    [ViewVariables] public string? Signal;
    [AutoPausedField] public TimeSpan Started;
    [AutoPausedField] public TimeSpan Ready;
}

/// <summary>All configured conditions must pass. Time is measured from the first activation.</summary>
[DataDefinition]
public sealed partial class MobPatternPhase
{
    [DataField] public float? HealthAtMost;
    [DataField] public TimeSpan After;
    [DataField] public bool? InHazard;
    [DataField] public string? Signal;
    [DataField] public float Speed = 1f;
    [DataField] public bool MoveDuringRecovery;
    [DataField] public bool Loop = true;
    [DataField(required: true)] public List<MobPatternStep> Steps = new();
}

/// <summary>Choose one usable action by weight, or leave actions empty for a pause.</summary>
[DataDefinition]
public sealed partial class MobPatternStep
{
    [DataField] public Dictionary<EntProtoId, int> Actions = new();
    [DataField] public TimeSpan Windup;
    [DataField] public EntProtoId? Telegraph;
    [DataField] public SoundSpecifier? Sound;
    [DataField] public EntProtoId? Effect;
    [DataField] public TimeSpan Recovery;
}

/// <summary>Send a named phase cue from a Director or another encounter system.</summary>
[ByRefEvent]
public readonly record struct MobPatternSignalEvent(string Signal);
