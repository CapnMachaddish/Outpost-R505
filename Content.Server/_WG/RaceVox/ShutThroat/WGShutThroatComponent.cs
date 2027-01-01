namespace Content.Server._WG.RaceVox.ShutThroat;

/// <summary>
/// A body that shuts its throat instead of holding its breath: it only whispers meanwhile, and a fight uses its
/// <see cref="Content.Server._WG.HeldBreath.WGHeldBreathComponent"/> up faster.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(WGShutThroatSystem))]
public sealed partial class WGShutThroatComponent : Component
{
    /// <summary>How long one attack or one hit counts as fighting.</summary>
    [DataField]
    public TimeSpan FightTime = TimeSpan.FromSeconds(4);

    /// <summary>The breath for a fight is already used up to this moment.</summary>
    [ViewVariables, AutoPausedField]
    public TimeSpan FightingUntil;
}
