using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>Raised broadcast by numob's senses when any gun fires, for systems that react to the noise.</summary>
/// <param name="Quiet">The gun is silent or suppressed.</param>
/// <param name="To">Where the shot was aimed, when it was aimed at a place.</param>
[ByRefEvent]
public readonly record struct MobGunHeardEvent(EntityUid Gun, EntityUid User, bool Quiet, EntityCoordinates To);
