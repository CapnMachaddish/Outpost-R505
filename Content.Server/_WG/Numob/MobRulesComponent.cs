namespace Content.Server._WG.Numob;

/// <summary>
/// Puts the mob's candidate hostiles through <see cref="MobJudgeHostileEvent"/> each sense pass, for a mob whose modules
/// add rules of engagement, such as NPC crew, and says when the mob may start a fight (<see cref="Engagement"/>).
/// </summary>
[RegisterComponent]
public sealed partial class MobRulesComponent : Component
{
    /// <summary>When the mob may fight; a module may decide instead through <see cref="MobMayFightEvent"/>.</summary>
    [DataField]
    public MobEngagement Engagement = MobEngagement.OnSight;
}

/// <summary>When a mob with <see cref="MobRulesComponent"/> may fight.</summary>
public enum MobEngagement : byte
{
    /// <summary>Any hostile it knows of.</summary>
    OnSight,

    /// <summary>Only while it remembers being hurt (<see cref="MobSensesComponent.Threat"/>).</summary>
    WhenAttacked,

    /// <summary>Never, unless commanded to attack.</summary>
    Never,
}
