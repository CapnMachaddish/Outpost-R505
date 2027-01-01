using System.Numerics;
using Content.Shared.Decals;
using Robust.Shared.Map.Enumerators;

namespace Content.Server.Decals;

public sealed partial class DecalSystem
{
    /// <summary>Check a local cap in decal corner coordinates, including adjacent chunks, without collecting matches.</summary>
    internal bool WGAtDecalLimit<T>(EntityUid grid, Vector2 corner, float range, int limit,
        T state, Func<T, Decal, bool> matches, bool square = false)
    {
        if (limit <= 0)
            return true;
        if (ChunkCollection(grid) is not { } chunks)
            return false;

        var bounds = Box2.CenteredAround(corner, new Vector2(range * 2f));
        var indices = new ChunkIndicesEnumerator(bounds, ChunkSize);
        while (indices.MoveNext(out var index))
        {
            if (!chunks.TryGetValue(index.Value, out var chunk))
                continue;
            foreach (var decal in chunk.Decals.Values)
            {
                if (square ? !bounds.Contains(decal.Coordinates) :
                    Vector2.DistanceSquared(corner, decal.Coordinates) > range * range)
                    continue;
                if (matches(state, decal) && --limit == 0)
                    return true;
            }
        }
        return false;
    }
}
