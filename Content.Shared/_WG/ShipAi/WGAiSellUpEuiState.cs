using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.ShipAi;

/// <summary>What a ship's AI is offered for its ship, or why nobody will buy it.</summary>
[Serializable, NetSerializable]
public sealed class WGAiSellUpEuiState : EuiStateBase
{
    public readonly string Ship;
    public readonly string Station;
    public readonly int Price;
    public readonly string? Refusal;

    /// <summary>Whether the ship can be sold right now.</summary>
    public readonly bool CanSell;

    public WGAiSellUpEuiState(string ship, string station, int price, bool canSell, string? refusal)
    {
        Ship = ship;
        Station = station;
        Price = price;
        CanSell = canSell;
        Refusal = refusal;
    }
}

/// <summary>The AI confirms the sale of its ship.</summary>
[Serializable, NetSerializable]
public sealed class WGAiSellUpMessage : EuiMessageBase;
