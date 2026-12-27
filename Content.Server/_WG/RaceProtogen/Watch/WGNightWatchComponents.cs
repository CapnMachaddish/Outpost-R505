using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceProtogen.Watch;

/// <summary>Sensors that can stay awake while the body sleeps.</summary>
[RegisterComponent, Access(typeof(WGNightWatchSystem))]
public sealed partial class WGNightWatchComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionNightWatch";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>How close running feet are noticed, in tiles.</summary>
    [DataField]
    public float Range = 3f;

    /// <summary>How close its own name is heard, in tiles. As far as a voice goes.</summary>
    [DataField]
    public float NameRange = 10f;

    /// <summary>The wait between two pings, asleep or not.</summary>
    [DataField]
    public TimeSpan Again = TimeSpan.FromSeconds(30);

    [DataField]
    public SoundSpecifier Ping = new SoundPathSpecifier("/Audio/Machines/sonar-ping.ogg", AudioParams.Default.WithVolume(-10f));

    /// <summary>Whether its owner keeps the watch when it sleeps.</summary>
    [ViewVariables]
    public bool On;

    [ViewVariables]
    public TimeSpan NextPing;
}

/// <summary>Someone asleep with the watch on. A bed heals them no faster than it does the wakeful.</summary>
[RegisterComponent, Access(typeof(WGNightWatchSystem))]
public sealed partial class WGKeepingWatchComponent : Component;
