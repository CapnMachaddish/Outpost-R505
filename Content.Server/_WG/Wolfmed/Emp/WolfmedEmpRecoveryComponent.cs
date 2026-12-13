namespace Content.Server._WG.Wolfmed.Emp;

/// <summary>A body an EMP has hurt, and when the next one can.</summary>
[RegisterComponent, Access(typeof(WolfmedEmpSystem)), AutoGenerateComponentPause]
public sealed partial class WolfmedEmpRecoveryComponent : Component
{
    [ViewVariables, AutoPausedField]
    public TimeSpan NextHit;
}
