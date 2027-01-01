using Content.Shared.Preferences;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>
/// Raised on a humanoid while its profile loads, once its biotype, custom body and augments are applied, and on a
/// spawning player before that, so its gear suits its lungs. The server puts the picked organs in.
/// </summary>
[ByRefEvent]
public readonly record struct WGApplyInnateOrgansEvent(HumanoidCharacterProfile Profile);
