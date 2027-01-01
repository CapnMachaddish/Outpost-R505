using Content.Shared.FixedPoint;

namespace Content.Server._WG.Moyo;

/// <summary>
/// Antennae that taste: a Moyo dips its membrane into an open container and knows what is in it, and takes a little
/// of it in through the membrane for the trouble. Driven by WGMoyoTasteSystem.
/// </summary>
[RegisterComponent]
public sealed partial class WGMoyoTasteComponent : Component
{
    /// <summary>Units of the container's contents that soak into the body with each taste.</summary>
    [DataField]
    public FixedPoint2 Absorbed = 1;

    /// <summary>How long the membrane sits in the container before the reading: the pace of a sip, not a click.</summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(1.5);
}
