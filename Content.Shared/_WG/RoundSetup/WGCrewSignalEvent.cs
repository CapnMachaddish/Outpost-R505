using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RoundSetup;

/// <summary>Authoritative leader status without exposing other crews or requiring the leader in PVS.</summary>
[Serializable, NetSerializable]
public enum WGCrewLeaderStatus : byte { Unavailable, Tracking, Elsewhere, Down, Self }

/// <summary>Personal navigation data; a null body clears the previous character's indicator.</summary>
[Serializable, NetSerializable]
public sealed class WGCrewSignalEvent(NetEntity? body, string crew, string leader, WGCrewLeaderStatus status,
    Vector2 origin = default, Vector2? offset = null, bool atLeader = false, bool inCrew = true) : EntityEventArgs
{
    public readonly NetEntity? Body = body;
    public readonly string Crew = crew;
    public readonly string Leader = leader;
    public readonly WGCrewLeaderStatus Status = status;
    public readonly Vector2 Origin = origin;
    public readonly Vector2? Offset = offset;

    /// <summary>Whether it points at the crew's leader, not at someone the player picked.</summary>
    public readonly bool AtLeader = atLeader;

    /// <summary>Whether the player is in a crew, not only tracking a member of their faction.</summary>
    public readonly bool InCrew = inCrew;
}
