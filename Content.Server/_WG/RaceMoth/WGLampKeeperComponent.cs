namespace Content.Server._WG.RaceMoth;

/// <summary>A body that takes to one lamp and is at ease beside it.</summary>
[RegisterComponent, Access(typeof(WGOwnLampSystem))]
public sealed partial class WGLampKeeperComponent : Component
{
    /// <summary>The wait before its player can pick another lamp.</summary>
    [DataField]
    public TimeSpan Wait = TimeSpan.FromMinutes(20);

    /// <summary>How near the lamp people have to sit, in tiles.</summary>
    [DataField]
    public float Reach = 2.5f;
}
