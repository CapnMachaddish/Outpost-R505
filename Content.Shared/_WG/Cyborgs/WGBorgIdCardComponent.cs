namespace Content.Shared._WG.Cyborgs;

/// <summary>
/// The ID card a cyborg's gripper module issues, which counts as the cyborg's own wherever a worn card would.
/// </summary>
[RegisterComponent]
public sealed partial class WGBorgIdCardComponent : Component
{
    /// <summary>
    /// The gripper module whose card this is, also while it lies on a counter or in a console. The module makes no other
    /// while this one exists.
    /// </summary>
    [DataField]
    public EntityUid? Module;
}
