using Robust.Shared.GameStates;

namespace Content.Shared._WG.AdminTech;

/// <summary>
/// Administrative equipment: it says what it is on examine, and no safety deposit box takes it.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGAdminGearComponent : Component
{
    /// <summary>Whether only the wearer or an admin can take it off while it is worn.</summary>
    [DataField]
    public bool Locked = true;
}
