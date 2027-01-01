using Robust.Shared.Serialization;

namespace Content.Shared._WG.FactionLock;

/// <summary>Per-character locked faction ids by slot, pushed to the owning client.</summary>
[Serializable, NetSerializable]
public sealed class WGFactionLockState(Dictionary<int, string> locks) : EntityEventArgs
{
    public Dictionary<int, string> Locks = locks;
}
