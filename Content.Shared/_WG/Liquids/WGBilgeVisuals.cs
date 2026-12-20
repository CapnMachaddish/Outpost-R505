using Robust.Shared.Serialization;

namespace Content.Shared._WG.Liquids;

/// <summary>Drive the impeller only when liquid crosses the pump.</summary>
[Serializable, NetSerializable]
public enum WGBilgeVisuals : byte
{
    Pumping,
}
