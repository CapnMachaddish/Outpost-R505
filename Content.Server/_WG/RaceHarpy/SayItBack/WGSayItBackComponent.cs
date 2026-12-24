using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.Voice;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceHarpy.SayItBack;

/// <summary>Keeps the last line someone near said, and can say it again in their voice.</summary>
[RegisterComponent, Access(typeof(WGSayItBackSystem))]
public sealed partial class WGSayItBackComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionSayItBack";

    [DataField]
    public EntityUid? ActionEntity;

    /// <summary>How near someone has to speak, in tiles.</summary>
    [DataField]
    public float Range = 7f;

    /// <summary>The longest line it can keep, in characters.</summary>
    [DataField]
    public int MaxLength = 80;

    /// <summary>How long it keeps a line.</summary>
    [DataField]
    public TimeSpan Memory = TimeSpan.FromMinutes(2);

    /// <summary>The wait between two repeated lines.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(30);

    [ViewVariables]
    public TimeSpan NextLine;

    /// <summary>The last line it heard; null for none, or once it was said again.</summary>
    [ViewVariables]
    public WGHeardLine? Heard;
}

/// <summary>
/// A line as it was heard. It has no words if it was too long to keep, and no voice if the speaker had none. The voice is
/// the one it was heard in, a mask's included. Who said it is for the admin log and nobody else.
/// </summary>
public sealed record WGHeardLine(string? Words, ProtoId<LanguagePrototype> Language, SpeechVoice? Voice, TimeSpan At, string Speaker);