using Robust.Shared.Serialization;

namespace Content.Shared._NF.Shipyard.Events;

/// <summary>
///     Purchase a Vessel from the console
/// </summary>
[Serializable, NetSerializable]
public sealed class ShipyardConsolePurchaseMessage : BoundUserInterfaceMessage
{
    public string Vessel; //vessel prototype ID
    public Content.Shared._WG.Shipyard.WGShipAir WGAir; // WOLFGATE(Shipyard): how warm the buyer wants its air
    public string? WGForName; // WOLFGATE(Shipyard): the ID name the buyer was shown, needed when it isn't theirs

    public ShipyardConsolePurchaseMessage(string vessel)
    {
        Vessel = vessel;
    }
}
