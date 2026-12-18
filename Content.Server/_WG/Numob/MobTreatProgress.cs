namespace Content.Server._WG.Numob;

/// <summary>How a body stood when a treatment was last seen to help: damage, blood fraction and bleed rate.</summary>
public readonly record struct MobTreatProgress(float Damage, float Blood, float Bleed, TimeSpan Since);
