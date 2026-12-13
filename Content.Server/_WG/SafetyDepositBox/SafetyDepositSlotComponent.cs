using Content.Shared.Storage;

namespace Content.Server._WG.SafetyDepositBox;

/// <summary>
/// Where a stored item sat in its safety deposit box's grid, saved with it so it goes back in the same place.
/// </summary>
[RegisterComponent]
public sealed partial class SafetyDepositSlotComponent : Component
{
    [DataField]
    public ItemStorageLocation Location;
}
