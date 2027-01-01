namespace Content.Server._WG.Numob;

/// <summary>
/// Lets a mob think in rooms and doors on its home grid (<see cref="MobRoomsSystem"/>): what is near by the way it
/// would walk, not through the wall. It knows its home grid at once. Elsewhere it has no such knowledge.
/// </summary>
[RegisterComponent]
public sealed partial class MobRoomSenseComponent : Component
{
    /// <summary>What each door on the way adds to a distance, in tiles.</summary>
    [DataField]
    public float DoorCost = 6f;

    /// <summary>What having no known way adds to a distance, in tiles. It ranks last, it is not ruled out.</summary>
    [DataField]
    public float NoWayCost = 200f;
}
