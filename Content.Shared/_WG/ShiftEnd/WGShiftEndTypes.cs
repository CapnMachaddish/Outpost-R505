using Content.Shared._WG.SafetyDepositBox.BUI;
using Content.Shared.Actions;
using Content.Shared.Eui;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.ShiftEnd;

/// <summary>Console command names for the shift-end panel.</summary>
public static class WGShiftEndCommands
{
    public const string Admin = "wg_shiftend";

    /// <summary>The action that reopens the panel; the client makes its button glow.</summary>
    public const string PanelAction = "WGActionShiftEndPanel";
}

/// <summary>The body's own action while a shift end is called: open the shift-end panel again.</summary>
public sealed partial class WGShiftEndPanelActionEvent : InstantActionEvent;

/// <summary>A vehicle the player bought, offered for sale back.</summary>
[Serializable, NetSerializable]
public sealed class WGShiftEndVehicle
{
    public NetEntity Vehicle;
    public string Name = string.Empty;

    /// <summary>What selling it back pays, or null when nothing can price it.</summary>
    public int? Price;
}

/// <summary>Everything one player's shift-end panel shows.</summary>
[Serializable, NetSerializable]
public sealed class WGShiftEndEuiState : EuiStateBase
{
    /// <summary>Server time the round ends at, or null if the countdown was called off.</summary>
    public TimeSpan? EndsAt;

    /// <summary>Paid in cash instead of the bank.</summary>
    public bool Ironman;

    /// <summary>Only the ship can be sold here: the viewer is the AI that bought it.</summary>
    public bool ShipOnly;

    public string? ShipName;
    public int ShipQuote;
    public bool ShipVoucher;

    public List<WGShiftEndVehicle> Vehicles = new();

    public int? Bank;
    public long Savings;
    public int CashHeld;
    public int TicketWinnings;
    public int ContractOwed;

    /// <summary>Null while the boxes are still being read.</summary>
    public List<SafetyDepositBoxInfo>? Boxes;
    public Guid? HeldBox;
    public int SmallBoxCost;
    public int MediumBoxCost;
    public int LargeBoxCost;
    public int RoundId;

    /// <summary>Alive, in a body, and a cryo pod to go to.</summary>
    public bool CanCryo;
}

[Serializable, NetSerializable]
public sealed class WGShiftEndSellShipMessage : EuiMessageBase;

[Serializable, NetSerializable]
public sealed class WGShiftEndSellVehicleMessage(NetEntity vehicle) : EuiMessageBase
{
    public readonly NetEntity Vehicle = vehicle;
}

[Serializable, NetSerializable]
public sealed class WGShiftEndWithdrawMessage(int amount) : EuiMessageBase
{
    public readonly int Amount = amount;
}

[Serializable, NetSerializable]
public sealed class WGShiftEndDepositMessage : EuiMessageBase;

[Serializable, NetSerializable]
public sealed class WGShiftEndSavingsMessage(int amount, bool toSavings) : EuiMessageBase
{
    public readonly int Amount = amount;
    public readonly bool ToSavings = toSavings;
}

[Serializable, NetSerializable]
public sealed class WGShiftEndCashTicketsMessage : EuiMessageBase;

[Serializable, NetSerializable]
public sealed class WGShiftEndCollectContractsMessage : EuiMessageBase;

[Serializable, NetSerializable]
public sealed class WGShiftEndBoxPurchaseMessage(EntProtoId box) : EuiMessageBase
{
    public readonly EntProtoId Box = box;
}

[Serializable, NetSerializable]
public sealed class WGShiftEndBoxDepositMessage : EuiMessageBase;

[Serializable, NetSerializable]
public sealed class WGShiftEndBoxWithdrawMessage(Guid box) : EuiMessageBase
{
    public readonly Guid Box = box;
}

[Serializable, NetSerializable]
public sealed class WGShiftEndBoxReclaimMessage(Guid box) : EuiMessageBase
{
    public readonly Guid Box = box;
}

[Serializable, NetSerializable]
public sealed class WGShiftEndCryoMessage : EuiMessageBase;
