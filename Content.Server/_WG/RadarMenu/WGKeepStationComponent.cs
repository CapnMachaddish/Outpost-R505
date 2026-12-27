namespace Content.Server._WG.RadarMenu;

/// <summary>On a helm whose autopilot is keeping its ship a set distance off another. See <see cref="WGAutoDockSystem"/>.</summary>
[RegisterComponent]
public sealed partial class WGKeepStationComponent : Component
{
    [ViewVariables]
    public EntityUid Target;

    /// <summary>Metres kept between the two hulls.</summary>
    [ViewVariables]
    public float Distance;

    /// <summary>The pilot who asked, told when it ends.</summary>
    [ViewVariables]
    public EntityUid? Pilot;

    /// <summary>Until when it waits for a flying autopilot to let go of the controls; null once it has them.</summary>
    [ViewVariables]
    public TimeSpan? ReleaseUntil;

    [ViewVariables]
    public TimeSpan NextCheck;

    /// <summary>When someone alive was last seen aboard, or at the helm from elsewhere, and when to look again.</summary>
    [ViewVariables]
    public TimeSpan LastManned;

    [ViewVariables]
    public TimeSpan NextMannedCheck;
}
