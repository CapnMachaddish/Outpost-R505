using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>Keeps a mob within a range of its home: where it first stood, or where a command last sent it.</summary>
[RegisterComponent]
public sealed partial class MobLeashComponent : Component
{
    /// <summary>How far from home the mob may go. Zero or less turns the leash off.</summary>
    [DataField]
    public float Range = 20f;

    /// <summary>The mob ignores hostiles outside the leash, even when provoked.</summary>
    [DataField]
    public bool Hard;

    /// <summary>The leash is the mob's home area instead of the range round its home, when it has one.</summary>
    [DataField]
    public bool Area;

    /// <summary>How far past the edge of its home area the mob may go.</summary>
    [DataField]
    public float Stray = 4f;

    /// <summary>How much farther than its leash the mob goes to search where it lost a hostile.</summary>
    [DataField]
    public float SearchStray = 12f;

    /// <summary>Mobs of one faction whose homes lie this close together share a home area.</summary>
    [DataField]
    public float Link = 10f;

    /// <summary>How far the home area reaches past the homes of its mobs.</summary>
    [DataField]
    public float Margin = 6f;

    /// <summary>The grid the mob first stood on. Tiles of any other grid are outside the leash.</summary>
    [ViewVariables]
    public EntityUid? HomeGrid;

    /// <summary>
    /// Set on the grid or map the mob first stood on, then moved to the point of each move or retreat command it
    /// finishes, and of a hold once it gets there.
    /// </summary>
    [ViewVariables]
    public EntityCoordinates Home = EntityCoordinates.Invalid;
}
