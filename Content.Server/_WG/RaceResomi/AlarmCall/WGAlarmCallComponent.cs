using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceResomi.AlarmCall;

/// <summary>A body that can point at danger and shriek about it.</summary>
[RegisterComponent]
public sealed partial class WGAlarmCallComponent : Component
{
    /// <summary>The action that calls. Its use delay is the cooldown.</summary>
    [DataField]
    public EntProtoId Action = "WGActionAlarmCall";

    /// <summary>How far anyone hears it, in tiles.</summary>
    [DataField]
    public float Range = 10f;

    /// <summary>How far those hear it whom the caller fussed over this round.</summary>
    [DataField]
    public float FlockRange = 20f;

    /// <summary>How long the marks on a listener's screen stay.</summary>
    [DataField]
    public TimeSpan MarkTime = TimeSpan.FromSeconds(5);

    [DataField(required: true)]
    public SoundSpecifier Sound = default!;

    [ViewVariables]
    public EntityUid? ActionEntity;
}
