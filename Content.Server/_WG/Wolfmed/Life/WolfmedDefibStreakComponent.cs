namespace Content.Server._WG.Wolfmed.Life;

/// <summary>A body's run of failed defibrillator shocks; each one makes the next likelier to catch.</summary>
[RegisterComponent, Access(typeof(WolfmedRevivalSystem))]
public sealed partial class WolfmedDefibStreakComponent : Component
{
    /// <summary>Failed shocks in a row.</summary>
    [ViewVariables]
    public int Failed;

    /// <summary>When the last failed shock landed.</summary>
    [ViewVariables]
    public TimeSpan Last;
}
