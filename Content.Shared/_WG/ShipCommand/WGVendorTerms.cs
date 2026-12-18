using Robust.Shared.Serialization;

namespace Content.Shared._WG.ShipCommand;

/// <summary>Sent by a vending menu when it fills, asking what its viewer pays at this machine.</summary>
[Serializable, NetSerializable]
public sealed class WGVendorTermsRequestMessage : BoundUserInterfaceMessage;

/// <summary>The viewer's differing prices at a vending machine and why, or a refusal.</summary>
[Serializable, NetSerializable]
public sealed class WGVendorTermsMessage(Dictionary<string, int> prices, string? notice) : BoundUserInterfaceMessage
{
    public readonly Dictionary<string, int> Prices = prices;
    public readonly string? Notice = notice;
}
