namespace Content.Server._WG.Numob;

/// <summary>Lets a mob open closed doors on its path.</summary>
[RegisterComponent]
public sealed partial class MobDoorUseComponent : Component
{
    /// <summary>How close the mob must be to the door node on its path to open it.</summary>
    [DataField]
    public float Range = 1.5f;

    /// <summary>Wait between tries to open a door.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(1);

    /// <summary>Earliest time of the next try to open a door.</summary>
    [ViewVariables]
    public TimeSpan NextTry;
}
