using Robust.Shared.Serialization;

namespace Content.Shared._WG.TitleScreen;

/// <summary>What the window title shows of the server: the shift, who is on and the DEFCON level.</summary>
[Serializable, NetSerializable]
public sealed class WGServerStatusEvent : EntityEventArgs
{
    /// <summary>The current shift's round ID.</summary>
    public int RoundId;

    /// <summary>Connected players, leaving out those waiting in the join queue.</summary>
    public int PlayerCount;

    /// <summary>The sector DEFCON level, or null while DEFCON is off or no shift is running.</summary>
    public int? Defcon;

    public WGServerStatusEvent(int roundId, int playerCount, int? defcon)
    {
        RoundId = roundId;
        PlayerCount = playerCount;
        Defcon = defcon;
    }
}

/// <summary>A pull request this build carries as a test merge, with its Markdown description (empty when unknown).</summary>
/// <remarks><see cref="Truncated"/> is set when the description was cut short to fit the build or the message.</remarks>
[Serializable, NetSerializable]
public sealed record WGTestMergeEntry(int Number, string Title, string Author, string Url, string Body = "", bool Truncated = false);

/// <summary>The test merges in this build, sent once to each player as they join.</summary>
[Serializable, NetSerializable]
public sealed class WGTestMergesEvent : EntityEventArgs
{
    public List<WGTestMergeEntry> Merges;

    public WGTestMergesEvent(List<WGTestMergeEntry> merges)
    {
        Merges = merges;
    }
}
