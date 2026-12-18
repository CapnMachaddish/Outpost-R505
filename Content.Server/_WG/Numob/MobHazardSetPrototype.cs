using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>Components that make the tile an anchored entity stands on a hazard, such as lava or a chasm.</summary>
[Prototype]
public sealed partial class MobHazardSetPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Component names. An anchored entity with any of them marks its tile.</summary>
    [DataField]
    public List<string> Components = new();

    /// <summary>Effect type names that mark a tile entity's tile, so lava counts and water doesn't.</summary>
    [DataField]
    public HashSet<string> TileEffects = new();
}
