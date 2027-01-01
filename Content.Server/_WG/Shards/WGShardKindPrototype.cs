using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Shards;

/// <summary>A kind of zone. Kinds differ in their data only; none has loading code of its own.</summary>
[Prototype("wgShardKind")]
public sealed partial class WGShardKindPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>What a new zone of this kind is made of.</summary>
    [DataField(required: true)]
    public WGShardSource Source = default!;

    /// <summary>
    /// Whether zones of this kind are saved. One that isn't stays awake with nobody in it, and is gone when the round or
    /// the server ends.
    /// </summary>
    [DataField]
    public bool Kept = true;

    /// <summary>Tiles from the middle to the edge, where that differs from <c>wg.shards.half_size</c>.</summary>
    [DataField]
    public int? HalfSize;
}

/// <summary>Makes the ground of a new zone.</summary>
[ImplicitDataDefinitionForInheritors, MeansImplicitUse]
public abstract partial class WGShardSource
{
    /// <summary>
    /// Makes a map, a small piece at a time, and returns it after each piece so that the work can be spread over ticks.
    /// The map stays paused; whoever asked for it wakes it.
    /// </summary>
    /// <param name="seed">The same number makes the same ground.</param>
    /// <param name="half">Tiles from the middle to the edge.</param>
    public abstract IEnumerable<EntityUid> Make(IEntityManager entMan, int seed, int half);

    /// <summary>Puts back what a map of this kind has and no file carries. Called on every loaded map before it wakes.</summary>
    public virtual void Dress(IEntityManager entMan, EntityUid map)
    {
    }
}
