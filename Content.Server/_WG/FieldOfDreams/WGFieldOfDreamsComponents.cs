using Robust.Shared.Map;

namespace Content.Server._WG.FieldOfDreams;

/// <summary>Someone held in the Field of Dreams until their time is up.</summary>
[RegisterComponent]
public sealed partial class WGDreamerComponent : Component
{
    /// <summary>When the door opens for them.</summary>
    [ViewVariables]
    public TimeSpan ReleaseAt;

    /// <summary>Where they were taken from: where they go back to if there is no Central to wake at.</summary>
    [ViewVariables]
    public EntityCoordinates From;

    /// <summary>The door that has opened beside them, a few seconds before it takes them.</summary>
    [ViewVariables]
    public EntityUid? Door;

    /// <summary>When they arrived: the way out isn't for them until they have been there a while.</summary>
    [ViewVariables]
    public TimeSpan Came;

    /// <summary>Whether they have been told the way out isn't for them yet.</summary>
    [ViewVariables]
    public bool Refused;

    [ViewVariables]
    public TimeSpan NextWhisper;
}

/// <summary>One of the Field's watchers: it turns to whoever is nearest, and is somewhere else when they come close.</summary>
[RegisterComponent]
public sealed partial class WGDreamWatcherComponent : Component
{
    /// <summary>How close someone may come before it is elsewhere.</summary>
    [DataField]
    public float Shy = 2.5f;
}
