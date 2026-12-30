namespace Content.Server._WG.Numob;

/// <summary>Marks an NPC whose HTN planner threw, so the error is logged once.</summary>
[RegisterComponent]
public sealed partial class HTNPlanFailedComponent : Component
{
    /// <summary>How many of its plans have thrown.</summary>
    [ViewVariables]
    public int Failures;
}
