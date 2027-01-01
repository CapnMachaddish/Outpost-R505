using Content.Shared._WG.NetTraffic; // WOLFGATE(NetTraffic)
using Robust.Shared.Serialization;
using static Content.Shared.Decals.DecalGridComponent;

namespace Content.Shared.Decals
{
    [Serializable, NetSerializable]
    public sealed class DecalChunkUpdateEvent : EntityEventArgs
    {
        public Dictionary<NetEntity, Dictionary<Vector2i, DecalChunk>> Data = new();
        public Dictionary<NetEntity, HashSet<Vector2i>> RemovedChunks = new();

        // WOLFGATE(NetTraffic): changes to chunks the player already has, applied after Data; null when there are none
        public Dictionary<NetEntity, Dictionary<Vector2i, WGDecalChunkDelta>>? Deltas;
    }
}
