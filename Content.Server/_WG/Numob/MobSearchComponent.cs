namespace Content.Server._WG.Numob;

/// <summary>Lets a mob join a search of the area around an alert, either searching or holding.</summary>
[RegisterComponent]
public sealed partial class MobSearchComponent : Component
{
    /// <summary>Shortest search, in seconds.</summary>
    [DataField]
    public float DurationMin = 20f;

    /// <summary>Longest search, in seconds.</summary>
    [DataField]
    public float DurationMax = 30f;

    /// <summary>Extra search time for each mob that joined before this one.</summary>
    [DataField]
    public TimeSpan Stagger = TimeSpan.FromSeconds(4);

    /// <summary>How many tile steps out from the origin the searched area reaches.</summary>
    [DataField]
    public int Steps = 30;

    /// <summary>Cap on new tiles added to the searched area per step.</summary>
    [DataField]
    public int TilesPerStep = 25;

    /// <summary>Tiles within this distance that the mob can see count as searched.</summary>
    [DataField]
    public float LookRange = 5f;

    /// <summary>Most sight checks per search point pick.</summary>
    [DataField]
    public int Rays = 32;

    /// <summary>Most unsearched tiles weighed per search point pick.</summary>
    [DataField]
    public int Candidates = 12;

    /// <summary>Most paths tried per search point pick.</summary>
    [DataField]
    public int MaxPaths = 2;

    /// <summary>How many mobs search a loud alert, the rest hold.</summary>
    [DataField]
    public int SearchersLoud = 3;

    /// <summary>How many mobs search a quiet alert, the rest hold.</summary>
    [DataField]
    public int SearchersQuiet = 1;

    /// <summary>Distance within which a search joins an existing search instead of starting one.</summary>
    [DataField]
    public float MergeRange = 8f;

    /// <summary>A member that holds goes to watch a door of the search area, one member per door.</summary>
    [DataField]
    public bool CoverExits;

    /// <summary>How many tiles back from the door it stands.</summary>
    [DataField]
    public int HoldBack = 2;

    /// <summary>How long it tries to reach its door before it gives the door up for this search.</summary>
    [DataField]
    public TimeSpan ExitGiveUp = TimeSpan.FromSeconds(15);

    /// <summary>The door it went to watch, the search that was for and when it picked the door.</summary>
    [ViewVariables]
    public Vector2i ExitDoor;

    [ViewVariables]
    public int ExitSearch;

    [ViewVariables]
    public TimeSpan ExitSince;

    /// <summary>The search it gave up watching a door in.</summary>
    [ViewVariables]
    public int ExitSkip;

    /// <summary>Tiles of distance a search point is worth for lying straight along the way the target ran.</summary>
    [DataField]
    public float HeadingWeight = 4f;

    /// <summary>Seconds after losing the target that its heading still guides a new search.</summary>
    [DataField]
    public float HeadingMemory = 5f;

    /// <summary>True while the mob searches quietly, so it walks instead of running.</summary>
    [ViewVariables]
    public bool Walking;

    /// <summary>ID of the search the mob is in, or 0 for none.</summary>
    [ViewVariables]
    public int Search;

    /// <summary>The mob's part in its search.</summary>
    [ViewVariables]
    public MobSearchRole Role;

    /// <summary>When the mob's part in the search ends.</summary>
    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>A mob's part in a search.</summary>
public enum MobSearchRole : byte
{
    None,

    /// <summary>Moves through the area looking for the hostile.</summary>
    Search,

    /// <summary>Stays back and watches the search origin.</summary>
    Hold,
}
