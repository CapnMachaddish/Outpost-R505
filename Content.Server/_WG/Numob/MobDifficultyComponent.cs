using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>
/// How hard numob mobs are: from the mob, its grid or its map, else the difficulty cvar. The one scale over every mob's
/// numbers, applied after its traits set them (a crewman's skill is a trait), so nothing else scales the same fields.
/// </summary>
[RegisterComponent]
public sealed partial class MobDifficultyComponent : Component
{
    /// <summary>Scales every part that is not set below or by the tier. 1 is normal, higher is harder.</summary>
    [DataField]
    public float Difficulty = 1f;

    /// <summary>A named set of the four parts. A part set below wins over it.</summary>
    [DataField]
    public ProtoId<MobDifficultyTierPrototype>? Tier;

    /// <summary>Scales reaction time, pauses between bursts and how fast the aim settles.</summary>
    [DataField]
    public float? Aim;

    /// <summary>Scales how fast and how far the mob sees and hears, and how long it remembers and searches.</summary>
    [DataField]
    public float? Awareness;

    /// <summary>Scales attack slots, flanking, cover search, advancing and how long the mob holds its nerve.</summary>
    [DataField]
    public float? Tactics;

    /// <summary>Divides the damage the mob takes.</summary>
    [DataField]
    public float? Toughness;
}

/// <summary>A named difficulty for numob mobs.</summary>
[Prototype]
public sealed partial class MobDifficultyTierPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <inheritdoc cref="MobDifficultyComponent.Aim"/>
    [DataField]
    public float Aim = 1f;

    /// <inheritdoc cref="MobDifficultyComponent.Awareness"/>
    [DataField]
    public float Awareness = 1f;

    /// <inheritdoc cref="MobDifficultyComponent.Tactics"/>
    [DataField]
    public float Tactics = 1f;

    /// <inheritdoc cref="MobDifficultyComponent.Toughness"/>
    [DataField]
    public float Toughness = 1f;
}
