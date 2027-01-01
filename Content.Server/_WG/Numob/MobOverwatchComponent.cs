namespace Content.Server._WG.Numob;

/// <summary>
/// Lets a mob cover the approach to a hostile it keeps track of but may not go after (a held hostile,
/// <see cref="MobKnownHostile.Held"/>): weapon drawn, standing where it is and facing its way. See
/// <see cref="MobOverwatchSystem"/>.
/// </summary>
[RegisterComponent]
public sealed partial class MobOverwatchComponent : Component
{
    /// <summary>Whether the mob covers held hostiles at all.</summary>
    [DataField]
    public bool Enabled = true;

    /// <summary>The longest the mob covers one hostile it never gets sight of.</summary>
    [DataField]
    public TimeSpan Limit = TimeSpan.FromSeconds(90);

    /// <summary>How long the cover holds without being renewed by the overwatch task.</summary>
    [DataField]
    public TimeSpan Lease = TimeSpan.FromSeconds(2);

    /// <summary>How long after the cover lapses a new one on the same hostile still counts from the first.</summary>
    [DataField]
    public TimeSpan Memory = TimeSpan.FromSeconds(60);

    /// <summary>How often the cover checks it still holds.</summary>
    [DataField]
    public TimeSpan CheckGap = TimeSpan.FromSeconds(0.5);

    /// <summary>The hostile the mob covers, while <see cref="Until"/> has not passed.</summary>
    [ViewVariables]
    public EntityUid? Target;

    /// <summary>When the mob stops counting as covering unless the cover is renewed.</summary>
    [ViewVariables]
    public TimeSpan Until;

    /// <summary>When the mob started covering <see cref="Target"/>.</summary>
    [ViewVariables]
    public TimeSpan Since;

    /// <summary>When the cover next checks whether it still holds.</summary>
    [ViewVariables]
    public TimeSpan NextCheck;
}

/// <summary>Raised on a mob before it covers a held hostile, so a module can forbid it, such as for a crewman at the shuttle console.</summary>
[ByRefEvent]
public record struct MobOverwatchAttemptEvent(EntityUid Target, bool Cancelled = false);
