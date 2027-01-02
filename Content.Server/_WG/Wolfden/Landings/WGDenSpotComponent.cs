using System.Numerics;

namespace Content.Server._WG.Wolfden.Landings;

/// <summary>Where somebody was when they left for Wolfgate. Whoever never gets there comes back to the same spot.</summary>
[RegisterComponent, Access(typeof(WGDenLandingSystem))]
public sealed partial class WGDenSpotComponent : Component
{
    [DataField]
    public Guid Zone;

    [DataField]
    public Vector2 At;
}
