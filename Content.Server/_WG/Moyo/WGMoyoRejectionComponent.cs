namespace Content.Server._WG.Moyo;

/// <summary>
/// A body rejecting tissue that is not its own: Moyo parts or organs in a body without deep-blue, or another species'
/// flesh in a Moyo. Put on and taken off by WGMoyoRejectionSystem, which pays the poison each second.
/// </summary>
[RegisterComponent]
public sealed partial class WGMoyoRejectionComponent : Component
{
    /// <summary>Systemic Poison a second the foreign tissue is costing the body right now.</summary>
    [ViewVariables]
    public float PoisonPerSecond;
}
