using Content.Shared._EinsteinEngines.Language;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceRodentia.AlarmSqueak;

/// <summary>A body that can squeak a warning to everyone near.</summary>
[RegisterComponent, Access(typeof(WGAlarmSqueakSystem))]
public sealed partial class WGAlarmSqueakComponent : Component
{
    /// <summary>The action that squeaks. Its use delay is the cooldown.</summary>
    [DataField]
    public EntProtoId Action = "WGActionAlarmSqueak";

    /// <summary>How far it is heard, in tiles.</summary>
    [DataField]
    public float Range = 15f;

    /// <summary>The language in which it means danger.</summary>
    [DataField]
    public ProtoId<LanguagePrototype> Language = "Squeakish";

    /// <summary>How long those who understand it see where it came from.</summary>
    [DataField]
    public TimeSpan ArrowTime = TimeSpan.FromSeconds(5);

    [DataField(required: true)]
    public SoundSpecifier Sound = default!;

    [ViewVariables]
    public EntityUid? ActionEntity;
}
