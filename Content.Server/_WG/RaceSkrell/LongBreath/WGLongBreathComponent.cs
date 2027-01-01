namespace Content.Server._WG.RaceSkrell.LongBreath;

/// <summary>
/// What a Skrell's long breath adds to <see cref="Content.Server._WG.HeldBreath.WGHeldBreathComponent"/>: silence while
/// it is held, and a moment to recover afterwards.
/// </summary>
[RegisterComponent, Access(typeof(WGLongBreathSystem))]
public sealed partial class WGLongBreathComponent : Component
{
    /// <summary>How long the body is winded, at half its speed, once it breathes again.</summary>
    [DataField]
    public TimeSpan WindedTime = TimeSpan.FromSeconds(5);
}
