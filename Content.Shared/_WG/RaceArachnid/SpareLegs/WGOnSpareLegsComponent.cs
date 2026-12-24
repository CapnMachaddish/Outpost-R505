using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceArachnid.SpareLegs;

/// <summary>
/// Creeping along on the back limbs, as the walking legs are gone. The body counts as carried while this is on it. How
/// many legs it needs or has is never changed, so there is nothing to put back.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGOnSpareLegsComponent : Component
{
    /// <summary>Its one speed, as a share of a healthy body's.</summary>
    [DataField]
    public float SpeedShare = 0.4f;

    /// <summary>The least that wounds elsewhere and heavy gear leave, as the same share. The lost legs' own wounds don't count.</summary>
    [DataField]
    public float SlowestShare = 0.3f;

    /// <summary>When a refused weapon is next explained.</summary>
    [ViewVariables]
    public TimeSpan NextPopup;

    /// <summary>Server: when the legs are looked at next.</summary>
    [ViewVariables]
    public TimeSpan NextCheck;
}
