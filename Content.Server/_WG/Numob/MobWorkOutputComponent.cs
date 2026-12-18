using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>
/// What a work post makes each time a worker finishes a visit (<see cref="MobWorkCompletedEvent"/>), such as a filed
/// report on a desk. Nothing is made while enough of it already lies on the post.
/// </summary>
[RegisterComponent, Access(typeof(MobWorkOutputSystem))]
public sealed partial class MobWorkOutputComponent : Component
{
    /// <summary>The entity spawned on the post.</summary>
    [DataField(required: true)]
    public EntProtoId Spawn;

    /// <summary>How many of it may lie within <see cref="Range"/> before the post makes no more.</summary>
    [DataField]
    public int MaxNearby = 2;

    /// <summary>How far from the post an earlier output counts as lying on it.</summary>
    [DataField]
    public float Range = 0.75f;
}
