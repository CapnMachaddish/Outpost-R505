using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>
/// Raised broadcast when a member of a group (<see cref="MobGroupKey"/>) comes to know a hostile it did not know: a new
/// entry in its senses' known hostiles, from sight, an alert, a report or the radio. A module that keeps a group-wide
/// picture, such as a ship crew's alert, reads it here instead of polling its members' senses.
/// </summary>
[ByRefEvent]
public readonly record struct MobGroupContactEvent(MobGroupKey Group, EntityUid Mob, EntityUid Hostile, MapCoordinates At);
