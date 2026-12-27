using Robust.Shared.Serialization;

namespace Content.Shared._WG.ShipCondition;

/// <summary>
/// How whole a ship is against its repair record, each value from 0 (gone) to 1 (whole). A group of parts the record
/// has none of is <see cref="NotFitted"/>. Plain data for other modules to put in their own messages.
/// </summary>
/// <param name="Overall">The weighted mean of the groups the ship has.</param>
/// <param name="Hull">Hull tiles still there.</param>
/// <param name="Walls">Walls, windows and airtight doors, each by the health it has left.</param>
/// <param name="Engines">Thrusters, gyroscopes and FTL drives.</param>
/// <param name="Power">Generators, batteries, substations and APCs.</param>
/// <param name="Weapons">Ship guns.</param>
/// <param name="Shields">Shield generators.</param>
[Serializable, NetSerializable]
public readonly record struct WGShipCondition(
    float Overall,
    float Hull,
    float Walls,
    float Engines,
    float Power,
    float Weapons,
    float Shields)
{
    /// <summary>The value of a group the ship was never recorded with.</summary>
    public const float NotFitted = -1f;

    /// <summary>Whether a group's value is a share, and not <see cref="NotFitted"/>.</summary>
    public static bool IsFitted(float value) => value >= 0f;
}
