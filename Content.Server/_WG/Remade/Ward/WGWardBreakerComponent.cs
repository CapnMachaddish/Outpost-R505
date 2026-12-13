namespace Content.Server._WG.Remade.Ward;

/// <summary>A gun whose hits crack a Ward's field, however strong; enough cracks shatter it.</summary>
[RegisterComponent]
public sealed partial class WGWardBreakerComponent : Component
{
    /// <summary>Cracks each hit on a Ward's field adds.</summary>
    [DataField]
    public float Fracture = 1f;
}

/// <summary>Raised on a Scion as its Ward shatters under a breaking gun's fire.</summary>
[ByRefEvent]
public record struct WGWardShatteredEvent;
