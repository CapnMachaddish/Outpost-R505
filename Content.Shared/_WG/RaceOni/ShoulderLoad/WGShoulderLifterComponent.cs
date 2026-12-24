namespace Content.Shared._WG.RaceOni.ShoulderLoad;

/// <summary>Someone strong enough to heave a closed crate or locker onto their shoulder.</summary>
[RegisterComponent]
public sealed partial class WGShoulderLifterComponent : Component
{
    /// <summary>How long the lift takes.</summary>
    [DataField]
    public TimeSpan LiftTime = TimeSpan.FromSeconds(3);

    /// <summary>The share of their speed a carrier keeps.</summary>
    [DataField]
    public float Speed = 0.6f;

    /// <summary>Stamina a carrier spends each second.</summary>
    [DataField]
    public float Stamina = 2f;

    /// <summary>Damage landing at once that knocks the load off.</summary>
    [DataField]
    public float DropDamage = 15f;

    /// <summary>The longest side of a crate that still fits a shoulder, in tiles.</summary>
    [DataField]
    public float MaxSize = 1f;

    /// <summary>The cargo weight class nobody lifts alone.</summary>
    [DataField]
    public string TooHeavy = "Bulk";
}
