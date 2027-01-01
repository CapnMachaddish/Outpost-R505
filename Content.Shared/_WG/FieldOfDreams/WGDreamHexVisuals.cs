using Robust.Shared.Serialization;

namespace Content.Shared._WG.FieldOfDreams;

/// <summary>
/// Which sides of one of the Field of Dreams' raised hexagons show: a side is drawn only where the cell beyond it is
/// not raised too, so blocks that touch read as one.
/// </summary>
[Serializable, NetSerializable]
public enum WGDreamHexVisuals : byte
{
    NorthEast,
    East,
    SouthEast,
    SouthWest,
    West,
    NorthWest,
}
