namespace Content.Server._WG.Numob;

/// <summary>
/// Makes a mob a leader that steadies nearby members of its group and hits allies' morale when it dies. A trait gives it
/// for good, or a squad that elects a leader (<see cref="MobSquadComponent.ElectLeader"/>) gives it to the one it elects.
/// </summary>
[RegisterComponent]
public sealed partial class MobLeaderComponent : Component
{
    /// <summary>Range of the leader's morale bonus and of the allies that react to its death.</summary>
    [DataField]
    public float Range = 10f;

    /// <summary>Morale bonus for living members of its group in range.</summary>
    [DataField]
    public float Steady = 0.2f;

    /// <summary>Morale penalty for allies that see the leader die.</summary>
    [DataField]
    public float DeathPenalty = 0.8f;

    /// <summary>Allies that see the leader die rally and gain the penalty as a bonus instead.</summary>
    [DataField]
    public bool Enrage;

    /// <summary>Given by the squad's election, so taken back when the squad elects another.</summary>
    [ViewVariables]
    public bool Elected;
}
