using Content.Server._WG.Shards.Gates;
using Content.Server._WG.Shards.Load;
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

    /// <summary>The gates on its edges, if it has any.</summary>
    [DataField]
    public WGGateLayout? Gates;

    /// <summary>Whether somebody who thinks of people can be led here while others are in it.</summary>
    [DataField]
    public bool Meet;

    /// <summary>Hours after which one that nobody has been in is deleted. Left empty, it stays.</summary>
    [DataField]
    public float? LastsHours;

    /// <summary>From which step of load control on no more of it are made. Left empty, it always can be.</summary>
    [DataField]
    public WGShardLoadStep? HeldBackFrom;

    /// <summary>What of it is saved.</summary>
    [DataField]
    public WGShardKeep Keeps = WGShardKeep.Everything;

    /// <summary>Minutes between two saves while it is awake, where that differs from <c>wg.shards.blink_minutes</c>.</summary>
    [DataField]
    public float? BlinkMinutes;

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

    /// <summary>
    /// Makes the ground of a zone anew and leaves what has to stay, a small piece at a time. Nobody is in the zone but those who
    /// sleep there. If it fails halfway, the zone is as it was when it was last saved.
    /// </summary>
    /// <param name="number">How often that was done before, counting this time.</param>
    /// <param name="note">What will be noted of the zone once it is done.</param>
    public virtual IEnumerable<EntityUid> Renew(IEntityManager entMan, EntityUid map, int seed, int half, int number, string note)
    {
        throw new NotSupportedException($"The ground of {GetType().Name} can't be made anew.");
    }

    /// <summary>Puts back what a map of this kind has and no file carries. Called on every loaded map before it wakes.</summary>
    public virtual void Dress(IEntityManager entMan, EntityUid map)
    {
    }
}

/// <summary>What of a zone goes to disk.</summary>
public enum WGShardKeep : byte
{
    Everything,

    /// <summary>
    /// The people in it, with what they wear and carry. It stays awake with nobody in it, and comes back from disk as a
    /// bare map with them on it, for somebody to take them from.
    /// </summary>
    People,
}
