using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.AdBeacon;

/// <summary>A ship whose helms get no adverts, until its time is up.</summary>
[RegisterComponent, NetworkedComponent, UnsavedComponent]
public sealed partial class WGShipBlockAdsComponent : Component
{
    /// <summary>When the ship starts getting adverts again. Server only.</summary>
    [ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan Until;
}

/// <summary>The pilot switched Block Ads for the ship their console stands on.</summary>
[Serializable, NetSerializable]
public sealed class WGShipBlockAdsMessage(bool blocked) : BoundUserInterfaceMessage
{
    public readonly bool Blocked = blocked;
}
