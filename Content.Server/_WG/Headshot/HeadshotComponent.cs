using Robust.Shared.Network;

namespace Content.Server._WG.Headshot;

/// <summary>A character's headshots, from their profile. Server-only so clients can't match hashes to unmask people.</summary>
[RegisterComponent, Access(typeof(HeadshotSystem))]
public sealed partial class HeadshotComponent : Component
{
    /// <summary>The character's name as they spawned. Under any other name chat shows no headshot, as it would tie the two together.</summary>
    [ViewVariables]
    public string SpawnName = string.Empty;

    /// <summary>Whose character this is. An AI's core shows the headshot only while they are the AI in it.</summary>
    [ViewVariables]
    public NetUserId? Player;

    /// <summary>The headshot shown on examine; empty for none.</summary>
    [DataField]
    public string Url = string.Empty;

    /// <summary>Hash of the fetched image, or null while it downloads or if it failed.</summary>
    [ViewVariables]
    public string? Hash;

    /// <summary>The adult headshot, shown beside the adult description on the examine card; empty for none.</summary>
    [DataField]
    public string NsfwUrl = string.Empty;

    /// <summary>Hash of the fetched adult headshot, or null while it downloads or if it failed.</summary>
    [ViewVariables]
    public string? NsfwHash;
}
