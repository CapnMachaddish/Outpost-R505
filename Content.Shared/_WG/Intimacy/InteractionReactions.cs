using Robust.Shared.Serialization;

namespace Content.Shared._WG.Intimacy;

[Serializable, NetSerializable]
public enum Expression : byte { Normal, Reserved, Expressive }

[Serializable, NetSerializable]
public enum VocalRate : byte { Normal, Silent, Occasional, Frequent }

[Serializable, NetSerializable]
public enum MotionLevel : byte { Normal, Subtle, Pronounced }

[Serializable, NetSerializable]
public enum ReactionStyle : byte { Neutral, Shy, Confident, Playful, Stoic }

[Serializable, NetSerializable]
public enum ReactionStage : byte { Starting, Steady, Building, Peak, Recovery }

[Serializable, NetSerializable]
public enum SpeciesReaction : byte { None, Feline, Canine, Moth, Reptile, Avian, Slime, Synthetic, Insect }

[Serializable, NetSerializable]
public enum PairPose : byte
{
    Free, Facing, Behind, Alongside, Embrace, Lap, Kneeling, Reclining, Spooning, Leaning, AllFours,
}

/// <summary>Additional reactions and threshold pauses are opt-in. The server still checks consent.</summary>
[DataRecord, Serializable, NetSerializable]
public partial record struct ReactionOptions(
    Expression Expression,
    VocalRate Voice,
    MotionLevel Motion,
    ReactionStyle Style,
    bool Species,
    bool Emotes,
    int PauseAt)
{
    public ReactionOptions Normalized() => new(
        Enum.IsDefined(Expression) ? Expression : default,
        Enum.IsDefined(Voice) ? Voice : default,
        Enum.IsDefined(Motion) ? Motion : default,
        Enum.IsDefined(Style) ? Style : default,
        Species, Emotes, Math.Clamp(PauseAt, 0, 100));
}

/// <summary>Only the motion needed to animate an accepted interaction, without the character's vitals.</summary>
[Serializable, NetSerializable]
public readonly record struct MotionState(MotionLevel Level, ReactionStage Stage);
