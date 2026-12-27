using System.Numerics;

namespace Content.Server._WG.Numob;

/// <summary>Marks a box round itself as the home area of every mob whose home lies in it.</summary>
[RegisterComponent]
public sealed partial class MobAreaMarkerComponent : Component
{
    /// <summary>Width and height of the box, in tiles, centred on the marker.</summary>
    [DataField]
    public Vector2 Size = new(30f, 30f);
}
