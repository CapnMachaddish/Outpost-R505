using Content.Shared.StatusIcon;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.LobbyManifest;

/// <summary>Asks the server for the players-only crew manifest from the lobby (#1432).</summary>
[Serializable, NetSerializable]
public sealed class WGLobbyManifestRequestEvent : EntityEventArgs;

/// <summary>
/// One player character in the round: their name, role and faction, where the role ranks, the job icon, the company
/// rank whose custom icon replaces it (0 for none) and the faction's colour (null for Vagrants).
/// </summary>
[Serializable, NetSerializable]
public sealed record WGLobbyManifestEntry(
    string Name,
    string Role,
    string Faction,
    int Rank,
    ProtoId<JobIconPrototype>? JobIcon,
    int CompanyRank,
    Color? FactionColor);

/// <summary>The players-only crew manifest, empty before the round starts.</summary>
[Serializable, NetSerializable]
public sealed class WGLobbyManifestEvent(List<WGLobbyManifestEntry> entries, bool started) : EntityEventArgs
{
    public readonly List<WGLobbyManifestEntry> Entries = entries;
    public readonly bool Started = started;
}
