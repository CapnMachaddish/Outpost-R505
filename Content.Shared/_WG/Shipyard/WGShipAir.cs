using Robust.Shared.Serialization;

namespace Content.Shared._WG.Shipyard;

/// <summary>How warm a bought ship's air is on delivery.</summary>
[Serializable, NetSerializable]
public enum WGShipAir : byte
{
    /// <summary>As the ship is built, about 20 C.</summary>
    Normal,
    Cold,
    Warm,
}
