using Content.Shared.Alert;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceHarpy.Lullaby;

/// <summary>Can sing someone to sleep who lets it.</summary>
[RegisterComponent, Access(typeof(WGLullabySystem))]
public sealed partial class WGLullabySingerComponent : Component
{
    /// <summary>The question the listener is asked.</summary>
    [DataField]
    public ProtoId<AlertPrototype> AskAlert = "WGLullabyAsk";

    /// <summary>What the listener clicks to fall asleep.</summary>
    [DataField]
    public ProtoId<AlertPrototype> SleepAlert = "WGLullabySleep";

    /// <summary>How long the listener has to answer.</summary>
    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(20);

    /// <summary>How close the two have to be, in tiles.</summary>
    [DataField]
    public float Range = 2f;

    /// <summary>The share of the listener's pain the song takes away while it lasts.</summary>
    [DataField]
    public float Relief = 0.2f;

    /// <summary>How long the song goes on before the listener can fall asleep.</summary>
    [DataField]
    public TimeSpan SleepAfter = TimeSpan.FromSeconds(10);

    /// <summary>How far either can move before the song breaks off, in tiles.</summary>
    [DataField]
    public float Slack = 0.5f;

    /// <summary>Who it sings to now; null for nobody.</summary>
    [ViewVariables]
    public EntityUid? Listener;

    [ViewVariables]
    public EntityCoordinates SingerAt;

    [ViewVariables]
    public EntityCoordinates ListenerAt;

    [ViewVariables]
    public TimeSpan SleepAt;
}

/// <summary>Is being sung to.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGLullabySystem))]
public sealed partial class WGLulledComponent : Component
{
    [ViewVariables]
    public EntityUid Singer;

    /// <summary>The alert that offers sleep, to take it back even if the singer is gone.</summary>
    [ViewVariables]
    public ProtoId<AlertPrototype>? SleepAlert;

    /// <summary>Whether it was offered sleep.</summary>
    [ViewVariables]
    public bool Drowsy;
}

/// <summary>Fell asleep to a lullaby. Any hit wakes it.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGLullabySystem))]
public sealed partial class WGLullabySleeperComponent : Component;