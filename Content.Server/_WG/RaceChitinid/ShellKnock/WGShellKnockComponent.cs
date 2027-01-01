using Content.Shared._EinsteinEngines.Language;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.RaceChitinid.ShellKnock;

/// <summary>A body hard enough to knock out short messages on.</summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(WGShellKnockSystem))]
public sealed partial class WGShellKnockComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionShellKnock";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>The language the code spells out. Its knocker has to speak it, its readers to understand it.</summary>
    [DataField]
    public ProtoId<LanguagePrototype> Language = "Chittin";

    /// <summary>How far it carries, in tiles.</summary>
    [DataField]
    public float Range = 10f;

    [DataField]
    public int MaxWords = 5;

    /// <summary>The most characters, so a message without spaces isn't one word.</summary>
    [DataField]
    public int MaxLength = 60;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(10);

    [DataField]
    public SoundSpecifier Sound = new SoundCollectionSpecifier("WGShellKnock");

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextKnock;
}
