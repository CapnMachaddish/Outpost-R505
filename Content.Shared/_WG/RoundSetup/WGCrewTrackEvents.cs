using Robust.Shared.Serialization;

namespace Content.Shared._WG.RoundSetup;

/// <summary>Asks the server who the player's tracker may point at (#1302).</summary>
[Serializable, NetSerializable]
public sealed class WGCrewTrackListRequestEvent : EntityEventArgs;

/// <summary>One person the tracker may point at: a crewmate or a member of the player's faction, by name only.</summary>
[Serializable, NetSerializable]
public sealed record WGCrewTrackOption(NetEntity Body, string Name);

/// <summary>The people the player's tracker may point at; opens the picker.</summary>
[Serializable, NetSerializable]
public sealed class WGCrewTrackListEvent(List<WGCrewTrackOption> options, bool inCrew) : EntityEventArgs
{
    public readonly List<WGCrewTrackOption> Options = options;

    /// <summary>Whether clearing the pick goes back to a squad leader, or stops tracking.</summary>
    public readonly bool InCrew = inCrew;
}

/// <summary>Points the player's tracker at someone, or back at its default when null.</summary>
[Serializable, NetSerializable]
public sealed class WGCrewTrackSelectEvent(NetEntity? body) : EntityEventArgs
{
    public readonly NetEntity? Body = body;
}
