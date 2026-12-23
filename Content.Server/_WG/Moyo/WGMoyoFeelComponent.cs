namespace Content.Server._WG.Moyo;

/// <summary>
/// A Moyo's sense of its own body: Sense also reads its water, heat and deep-blue, and the body speaks up when a suit
/// that holds its heat in goes on. Driven by WGMoyoFeelSystem.
/// </summary>
[RegisterComponent]
public sealed partial class WGMoyoFeelComponent : Component
{
    /// <summary>A suit that lets through less than this share of the body's heat holds it in, as for running.</summary>
    [DataField]
    public float TrapShare = 0.5f;

    /// <summary>Time after putting something on before the body judges it, so a suit and its helmet are judged together.</summary>
    [DataField]
    public TimeSpan SuitDelay = TimeSpan.FromSeconds(0.5);

    /// <summary>When the body judges what it has put on, if it has.</summary>
    [ViewVariables]
    public TimeSpan? JudgeAt;

    /// <summary>The suit the body has spoken up about, until it comes off.</summary>
    [ViewVariables]
    public EntityUid? Warned;

    /// <summary>How many times it has spoken up about a suit. Tests read it.</summary>
    [ViewVariables]
    public int Warnings;

    /// <summary>What it said the last time. Tests read it.</summary>
    [ViewVariables]
    public string? LastWarning;
}