using Robust.Shared.GameStates;

namespace Content.Shared._WG.Moyo;

/// <summary>
/// Moyo tissue: a part or organ grown in deep-blue. In a body without deep-blue of its own it is rejected, and a Moyo
/// rejects any other species' flesh the same way (WGMoyoRejectionSystem).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGMoyoTissueComponent : Component
{
    /// <summary>Systemic Poison a second this piece adds to a body it does not belong in.</summary>
    [DataField]
    public float PoisonPerSecond = 1f;
}
