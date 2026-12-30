using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cockpit;

/// <summary>Someone the ship's crew monitor has a position for.</summary>
/// <param name="Damage">Share of the damage that would down them, or null if their sensor doesn't say.</param>
/// <param name="Position">Where they are on the ship's own map; null on another map, which a waypoint can't mark.</param>
/// <param name="Metres">How far that is from the ship.</param>
[Serializable, NetSerializable]
public readonly record struct WGCockpitCrewEntry(string Name, string Job, string Location, bool Alive, float? Damage, Vector2? Position, int Metres);

/// <summary>
/// Whether the helm's ship has a working crew monitor and, for a pilot looking at the crew page, who it shows. The list is
/// null for everyone else.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGCockpitCrewMessage(bool available, List<WGCockpitCrewEntry>? crew) : BoundUserInterfaceMessage
{
    public readonly bool Available = available;
    public readonly List<WGCockpitCrewEntry>? Crew = crew;
}

/// <summary>Sent every few seconds while the crew page is on show, so its list is only sent to those reading it.</summary>
[Serializable, NetSerializable]
public sealed class WGCockpitCrewWatchMessage : BoundUserInterfaceMessage;
