using Robust.Shared.Input;

namespace Content.Shared._WG.ShipBody;

/// <summary>Keys for whoever is the ship, in the common input context.</summary>
[KeyFunctions]
public static class WGShipBodyKeys
{
    /// <summary>Opens the wheel of gestures, about what is under the mouse.</summary>
    public static readonly BoundKeyFunction WGShipBodyWheel = "WGShipBodyWheel";

    public static readonly BoundKeyFunction WGShipBodyNod = "WGShipBodyNod";
    public static readonly BoundKeyFunction WGShipBodyShake = "WGShipBodyShake";
}
