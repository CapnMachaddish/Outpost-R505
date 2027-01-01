namespace Content.Server._WG.Numob;

/// <summary>Steers the mob toward the centre of the living herd members of its group in range when it flees or wanders.</summary>
[RegisterComponent]
public sealed partial class MobHerdComponent : Component
{
    /// <summary>How far away herd members still count towards the herd centre.</summary>
    [DataField]
    public float Range = 20f;

    /// <summary>How strongly the mob is drawn to the herd centre. 0 turns it off.</summary>
    [DataField]
    public float Cohesion = 3f;

    /// <summary>How strongly a wandering mob follows the direction its herd is moving in. 0 turns it off.</summary>
    [DataField]
    public float Alignment = 1f;

    /// <summary>Share of the herd that must be moving for a standing mob to set off with it.</summary>
    [DataField]
    public float FollowShare = 0.4f;
}
