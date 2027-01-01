using Content.Shared.Decals;
using Robust.Shared.Serialization;
using static Content.Shared.Decals.DecalGridComponent;

namespace Content.Shared._WG.NetTraffic;

/// <summary>
/// What changed in a decal chunk the player already has. It holds final values and decal ids are never reused, so
/// applying it twice, or onto a newer chunk, gives the same result.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGDecalChunkDelta
{
    /// <summary>Decals added or changed.</summary>
    public Dictionary<uint, Decal> Set = new();

    public List<uint> Removed = new();

    /// <summary>The server chunk's decal count after the change, for the client to check its copy against.</summary>
    public int Count;

    /// <summary>The server chunk's <see cref="SumIds"/> after the change.</summary>
    public uint IdSum;

    /// <summary>The sum of a chunk's decal ids, wrapping on overflow.</summary>
    public static uint SumIds(DecalChunk chunk)
    {
        var sum = 0u;
        foreach (var id in chunk.Decals.Keys)
        {
            sum = unchecked(sum + id);
        }

        return sum;
    }
}

/// <summary>Sent by a client whose copy of these chunks doesn't match the server's, to be sent them whole.</summary>
[Serializable, NetSerializable]
public sealed class WGDecalChunkResyncEvent : EntityEventArgs
{
    /// <summary>Most chunks the server sends one player again in a second.</summary>
    public const int MaxChunksPerSecond = 64;

    public NetEntity Grid;
    public List<Vector2i> Chunks = new();
}
