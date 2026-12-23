using Robust.Shared.Serialization;

namespace Content.Shared._WG.Intimacy;

/// <summary>Per-character preferences. Zero attachment time defers to the server and partner.</summary>
[DataRecord, Serializable, NetSerializable]
public partial record struct InteractionPhysiology(
    int Sensitivity,
    int DecayPerMinute,
    int RecoverySeconds,
    int ProductionPerMinute,
    int Capacity,
    InteractionIntensity PreferredIntensity,
    int KnotSeconds,
    ReactionOptions Reactions = default)
{
    /// <summary>Match legacy gain, recovery and a five-unit deposit every fifteen seconds.</summary>
    public InteractionPhysiology() : this(100, 0, 15, 20, 50, InteractionIntensity.Normal, 0) { }

    /// <summary>Apply limits even to requests from older or modified clients.</summary>
    public InteractionPhysiology Normalized() => new(
        Math.Clamp(Sensitivity, 0, 200),
        Math.Clamp(DecayPerMinute, 0, 60),
        Math.Clamp(RecoverySeconds, 0, 120),
        Math.Clamp(ProductionPerMinute, 0, 60),
        Math.Clamp(Capacity, 0, 100),
        Enum.IsDefined(PreferredIntensity) ? PreferredIntensity : InteractionIntensity.Normal,
        Math.Clamp(KnotSeconds, 0, 300), Reactions.Normalized());
}
