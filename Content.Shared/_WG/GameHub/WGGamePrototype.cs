using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._WG.GameHub;

/// <summary>A game the PDA Gamehub lists. Each one also needs a launcher in the client's WGGameHubSystem.</summary>
[Prototype("wgGame")]
public sealed partial class WGGamePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Description;

    /// <summary>
    /// Where the server keeps the data players download. Under /GameData, which clients don't ship. None for a game that
    /// every client already has.
    /// </summary>
    [DataField]
    public ResPath? DataPath;

    /// <summary>File name of the data in the player's game folder.</summary>
    [DataField]
    public string DataFile = string.Empty;

    /// <summary>The sounds and music nearby players hear, which every client ships. None for a silent game.</summary>
    [DataField]
    public ResPath? NoisePack;

    /// <summary>Lowest and highest level number the game can report. Without a highest it has no levels and no leaderboard.</summary>
    [DataField]
    public int MinLevel = 1;

    [DataField]
    public int MaxLevel;

    public bool HasLeaderboard => MaxLevel >= MinLevel;
}

/// <summary>One player's row on a game's leaderboard.</summary>
[Serializable, NetSerializable]
public readonly record struct WGGameLeaderboardEntry(string Name, int Score, int Levels);
