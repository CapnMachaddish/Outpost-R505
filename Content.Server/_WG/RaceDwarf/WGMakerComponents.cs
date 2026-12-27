namespace Content.Server._WG.RaceDwarf;

/// <summary>A body that remembers what it made lately, and can strike its name on it.</summary>
[RegisterComponent, Access(typeof(WGMakersMarkSystem))]
public sealed partial class WGMakerComponent : Component
{
    /// <summary>How long after making something it can still be marked.</summary>
    [DataField]
    public TimeSpan Window = TimeSpan.FromMinutes(5);

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(5);

    /// <summary>What this body made and when. A frame stays here longer than the window, since it isn't finished yet.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> Made = new();
}

/// <summary>A maker's name struck into something. It stays for good, through ship saves and deposit boxes.</summary>
[RegisterComponent, Access(typeof(WGMakersMarkSystem))]
public sealed partial class WGMakersMarkComponent : Component
{
    [DataField]
    public string Maker = string.Empty;

    /// <summary>When the thing was made, in Unix seconds, so that it means the same in a later round.</summary>
    [DataField]
    public long MadeAt;
}

/// <summary>Raised on whoever did a building step that turned one entity into another.</summary>
[ByRefEvent]
public readonly record struct WGBuildAdvancedEvent(EntityUid Old, EntityUid New);
