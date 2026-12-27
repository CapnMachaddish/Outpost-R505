using Content.Shared._WG.Companies;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.BankLedger;

/// <summary>Asks, as staff, for a player's bank ledger and their company's full ledger; a null slot means their current character.</summary>
[Serializable, NetSerializable]
public sealed class WGBankLedgerAdminRequestEvent(NetUserId player, int? slot) : EntityEventArgs
{
    public readonly NetUserId Player = player;
    public readonly int? Slot = slot;
}

/// <summary>One of a player's characters, for the staff ledger's character picker.</summary>
[Serializable, NetSerializable]
public sealed record WGBankLedgerCharacter(int Slot, string Name);

/// <summary>A company member as staff see them.</summary>
[Serializable, NetSerializable]
public sealed record WGBankLedgerCompanyMember(string Name, string Rank, bool Owner);

/// <summary>A company as its owner would see it: balance, members and every ledger row.</summary>
[Serializable, NetSerializable]
public sealed class WGBankLedgerAdminCompany
{
    public string Name = string.Empty;
    public string Tag = string.Empty;
    public long Balance;
    public List<WGBankLedgerCompanyMember> Members = new();
    public List<WGCompanyLedgerEntry> Ledger = new();
}

/// <summary>
/// A player's bank ledger for staff, with every stored row and their company in full, or word that it couldn't be read.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGBankLedgerAdminEvent : EntityEventArgs
{
    public NetUserId Player;

    /// <summary>The slot that was asked for, so the window can tell an answer to an earlier choice.</summary>
    public int? Requested;
    public bool Failed;
    public string PlayerName = string.Empty;
    public List<WGBankLedgerCharacter> Characters = new();
    public int Slot;
    public long Balance;
    public List<WGBankLedgerRow> Personal = new();
    public WGBankLedgerAdminCompany? Company;
}
