namespace Content.Shared._WG.Weapons.Ranged.Components;

/// <summary>
/// A gun that fires wider while its holder has a shield up. Goes on any gun beside <c>CanShootWithShield</c>, which is
/// what lets it fire there at all. The values are only read, so set them on the prototype.
/// </summary>
[RegisterComponent]
public sealed partial class WGShieldSpreadComponent : Component
{
    /// <summary>What the spread is multiplied by: the fan of a shell's pellets, and how far each shot strays from the aim.</summary>
    [DataField]
    public float Multiplier = 1.5f;

    /// <summary>Added to how far each shot can stray, after the multiplier. For guns too accurate for that to show.</summary>
    [DataField]
    public Angle AddedAim = Angle.Zero;
}
