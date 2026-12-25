namespace Content.Server._WG.RaceSkrell.LastThoughts;

/// <summary>A Skrell who can hear the last thoughts of the dead. While nobody has this, nothing is remembered.</summary>
[RegisterComponent, Access(typeof(WGSkrellLastThoughtsSystem))]
public sealed partial class WGSkrellThoughtReaderComponent : Component
{
    /// <summary>How long it kneels and listens.</summary>
    [DataField]
    public TimeSpan ListenTime = TimeSpan.FromSeconds(15);

    /// <summary>How long it feels what killed them.</summary>
    [DataField]
    public TimeSpan PainTime = TimeSpan.FromSeconds(10);

    /// <summary>The Drift it leaves in its own head.</summary>
    [DataField]
    public float Drift = 15f;
}

/// <summary>What the last minute left in the head of someone who is out cold or died. Gone when they come round, or too old.</summary>
[RegisterComponent, Access(typeof(WGSkrellLastThoughtsSystem)), AutoGenerateComponentPause]
public sealed partial class WGSkrellLastThoughtsComponent : Component
{
    /// <summary>Until when it can be heard. Null while they still live.</summary>
    [ViewVariables, AutoPausedField]
    public TimeSpan? Until;

    /// <summary>The last lines they said and heard, oldest first.</summary>
    [ViewVariables]
    public List<WGLastThought> Lines = new();

    [ViewVariables]
    public WGDeathFeel Feel;

    /// <summary>Whether a Skrell has heard them already.</summary>
    [ViewVariables]
    public bool Heard;
}

/// <summary>One line, and how the voice sounded. No text if they didn't understand it.</summary>
public readonly record struct WGLastThought(WGVoiceKind Voice, string? Text);

/// <summary>All that is told of who said something.</summary>
public enum WGVoiceKind : byte
{
    Own,
    Low,
    High,
    Metallic,

    /// <summary>Neither, or a voice that isn't the speaker's own.</summary>
    Plain,
}

/// <summary>What dying felt like.</summary>
public enum WGDeathFeel : byte
{
    Unclear,
    Cold,
    Heat,
    Blade,
    Blow,
    Shot,
    Air,
    Blood,
    Poison,
    Shock,
    Radiation,
}
