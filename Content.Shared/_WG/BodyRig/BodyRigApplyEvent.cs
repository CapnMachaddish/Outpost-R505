using Content.Shared.Preferences;

namespace Content.Shared._WG.BodyRig;

/// <summary>
/// Raised on a humanoid while its profile loads, after its biotype is applied and before its augments. The server fits
/// its limbs to the profile's custom body.
/// </summary>
[ByRefEvent]
public readonly record struct BodyRigApplyEvent(HumanoidCharacterProfile Profile);
