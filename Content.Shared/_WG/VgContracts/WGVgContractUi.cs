using Content.Shared.CartridgeLoader;
using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.VgContracts;

/// <summary>What a client hires the Viper Group for. The first three finish by themselves.</summary>
[Serializable, NetSerializable]
public enum WGVgContractKind : byte
{
    /// <summary>People to kill.</summary>
    Cull,

    /// <summary>Ships to wreck or destroy.</summary>
    Hull,

    /// <summary>People to bring to Caelestinus Central alive.</summary>
    Extraction,

    /// <summary>Free text. The Viper reports it done and the client confirms.</summary>
    Custom,
}

/// <summary>When the client pays against the work.</summary>
[Serializable, NetSerializable]
public enum WGVgPayMode : byte
{
    /// <summary>The whole price when a Viper signs.</summary>
    Before,

    /// <summary>The bank holds the price until the work is verified.</summary>
    Secured,

    /// <summary>Half when a Viper signs, the rest as the work is done.</summary>
    Half,

    /// <summary>The whole price as the work is done.</summary>
    After,
}

[Serializable, NetSerializable]
public enum WGVgContractStatus : byte
{
    /// <summary>Posted and waiting for a Viper to sign.</summary>
    Open,

    /// <summary>Signed and being worked.</summary>
    Active,

    /// <summary>A custom job reported done and waiting for the client to confirm.</summary>
    Awaiting,
    Disputed,

    /// <summary>The work is over and money is still due.</summary>
    Owed,

    Closed,
}

/// <summary>Why a contract closed.</summary>
[Serializable, NetSerializable]
public enum WGVgCloseReason : byte
{
    None,

    /// <summary>Done and paid in full.</summary>
    Paid,

    /// <summary>Taken back by its client before anyone signed.</summary>
    Withdrawn,

    /// <summary>A custom contract its client cancelled after it was signed.</summary>
    Cancelled,

    /// <summary>Dropped by its signer with part of the work done.</summary>
    Dropped,

    /// <summary>Every target left the sector before it could be done.</summary>
    Gone,

    /// <summary>The Vipers forgave what was still due.</summary>
    Pardoned,
    Expired,
}

[Serializable, NetSerializable]
public enum WGVgTargetState : byte
{
    Pending,
    Review,
    Done,

    /// <summary>It can no longer be done, such as a ship that was sold. Its share is never owed.</summary>
    Gone,
}

/// <summary>The app's limits and its money arithmetic, shared so the form can check what the server will.</summary>
public static class WGVgContractRules
{
    public const int MaxTargets = 6;
    public const int MinPrice = 1000;
    public const int MaxPrice = 20000000;
    public const int MaxTitle = 40;
    public const int MaxDetails = 300;
    public const int MaxMessage = 200;
    public const int MaxName = 64;

    /// <summary>Contracts one client may have open or in work at a time.</summary>
    public const int MaxLive = 3;

    /// <summary>Closed contracts the history lists, newest first.</summary>
    public const int HistoryLength = 10;

    /// <summary>Accept whole prices, optionally grouped in thousands with a single separator.</summary>
    public static bool TryPrice(string text, out int price)
    {
        price = 0;
        var group = 0;
        var separator = '\0';
        foreach (var ch in text.Trim())
        {
            if (ch is >= '0' and <= '9')
            {
                price = price * 10 + (ch - '0');
                if (price > MaxPrice)
                    return false;
                group++;
                continue;
            }

            if (ch is not (',' or '.' or ' ') || group is < 1 or > 3
                || separator != '\0' && (separator != ch || group != 3))
                return false;

            separator = ch;
            group = 0;
        }

        return price >= MinPrice && (separator == '\0' || group == 3);
    }

    /// <summary>The part of a price that moves when a Viper signs.</summary>
    public static int Before(int price, WGVgPayMode mode)
    {
        return mode switch
        {
            WGVgPayMode.Before => price,
            WGVgPayMode.Half => price - price / 2,
            _ => 0,
        };
    }

    /// <summary>
    /// One target's part of a sum split over a list. The parts are whole numbers and add to the sum exactly,
    /// whatever the remainder.
    /// </summary>
    public static int Share(int total, int index, int count)
    {
        if (count <= 0 || index < 0 || index >= count)
            return 0;

        return (int) ((long) total * (index + 1) / count - (long) total * index / count);
    }
}

[Serializable, NetSerializable]
public sealed class WGVgTargetView
{
    public string Name = string.Empty;
    public WGVgTargetState State;
}

[Serializable, NetSerializable]
public sealed class WGVgMessageView
{
    public string Sender = string.Empty;
    public bool FromVipers;
    public string Text = string.Empty;
    public TimeSpan At;
}

/// <summary>One contract as its viewer may see it.</summary>
[Serializable, NetSerializable]
public sealed class WGVgContractView
{
    public int Id;
    public WGVgContractKind Kind;
    public WGVgContractStatus Status;
    public WGVgCloseReason Closed;
    public WGVgPayMode PayMode;
    public string Client = string.Empty;

    /// <summary>The Viper who signed, with rank. Empty while open.</summary>
    public string Signer = string.Empty;
    public string Title = string.Empty;
    public string Details = string.Empty;
    public List<WGVgTargetView> Targets = new();
    public int Price;

    /// <summary>Money moved to the Vipers so far.</summary>
    public int Paid;

    /// <summary>Money the client owes now.</summary>
    public int Due;

    /// <summary>The Vipers' counter-offer on an open contract, 0 for none.</summary>
    public int Quote;
    public int Revision;
    public int Reserved;
    public string Crew = string.Empty;
    public string Assigned = string.Empty;
    public int Completed;
    public int Defaults;

    /// <summary>The viewer posted it.</summary>
    public bool Mine;

    /// <summary>The viewer signed it.</summary>
    public bool Signed;

    /// <summary>Server time from which the Vipers may mark the client a betrayer. Null while they may not.</summary>
    public TimeSpan? MarkAt;
    public bool Unread;
}

[Serializable, NetSerializable]
public sealed class WGVgBetrayerView
{
    public string Name = string.Empty;
    public int Debt;

    /// <summary>One of their contracts with money due, which a pardon is asked through.</summary>
    public int Contract;
}

/// <summary>The contract book as one viewer may see it. It holds only what that viewer may know.</summary>
[Serializable, NetSerializable]
public sealed class WGVgContractsBook
{
    /// <summary>The viewer is a played character and so can post.</summary>
    public bool CanPost;
    public bool IsViper;
    public bool CanPardon;
    public bool Dispatch;

    /// <summary>The viewer is marked and can post nothing until the debt is settled.</summary>
    public bool Betrayer;

    /// <summary>The viewer is a tagged new player and must reserve the price.</summary>
    public bool SecuredOnly;

    /// <summary>Only a reply to the new contract form includes a list of eligible names.</summary>
    public WGVgContractKind? ChoicesFor;
    public List<string> Choices = new();

    /// <summary>The viewer's own contracts, newest first.</summary>
    public List<WGVgContractView> Mine = new();

    /// <summary>The Group's closed contracts, newest first. Filled for Vipers only.</summary>
    public List<WGVgContractView> History = new();

    /// <summary>Every live contract. Filled for Vipers only.</summary>
    public List<WGVgContractView> Board = new();

    /// <summary>Marked clients and what each owes. Filled for Vipers only.</summary>
    public List<WGVgBetrayerView> Betrayers = new();

    /// <summary>Money the Group has taken in this round. Filled for Vipers only.</summary>
    public long Take;

    /// <summary>The contract whose thread is in <see cref="Thread"/>, 0 for none.</summary>
    public int Open;
    public List<WGVgMessageView> Thread = new();
}

/// <summary>
/// Carries the book to one player's own connection. A PDA's screen state reaches every client near the PDA, so
/// the book does not travel that way.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGVgContractsBookEvent(WGVgContractsBook book) : EntityEventArgs
{
    public readonly WGVgContractsBook Book = book;
}

/// <summary>The app's screen state. It is empty and only tells the PDA that the program has answered.</summary>
[Serializable, NetSerializable]
public sealed class WGVgContractsUiState : BoundUserInterfaceState;

[Serializable, NetSerializable]
public enum WGVgContractAction : byte
{
    /// <summary>Open a contract's page, which loads its thread. Id 0 closes it.</summary>
    View,
    Withdraw,
    Cancel,

    /// <summary>A Viper names the Group's price. Amount carries it.</summary>
    Quote,

    /// <summary>The client takes the Vipers' price.</summary>
    Agree,
    Accept,
    Drop,
    JobDone,
    Confirm,
    Assign,
    ApproveTarget,
    RejectTarget,
    Pay,
    Collect,
    Mark,
    Pardon,

    /// <summary>A line in the thread. Text carries it.</summary>
    Say,
}

/// <summary>A button press or a thread line on one contract.</summary>
[Serializable, NetSerializable]
public sealed class WGVgContractActionMessage(WGVgContractAction action, int id, int amount = 0, string text = "", int revision = 0) : CartridgeMessageEvent
{
    public readonly WGVgContractAction Action = action;
    public readonly int Id = id;
    public readonly int Amount = amount;
    public readonly int Revision = revision;
    public readonly string Text = text;
}

/// <summary>Request the choices for one service from the current PDA or dispatch board.</summary>
[Serializable, NetSerializable]
public sealed class WGVgBrowseMessage(WGVgContractKind kind) : CartridgeMessageEvent
{
    public readonly WGVgContractKind Kind = kind;
}

/// <summary>The filled-in form for a new contract.</summary>
[Serializable, NetSerializable]
public sealed class WGVgContractPostMessage : CartridgeMessageEvent
{
    public WGVgContractKind Kind;
    public WGVgPayMode PayMode;
    public int Price;
    public string Title = string.Empty;
    public string Details = string.Empty;

    /// <summary>Character names, for a cull or an extraction.</summary>
    public List<string> People = new();

    /// <summary>Ships, for a hull contract.</summary>
    public List<string> Ships = new();
}

/// <summary>Private state for a Viper using the Camelot board.</summary>
[Serializable, NetSerializable]
public sealed class WGVgDispatchState(WGVgContractsBook book) : EuiStateBase
{
    public readonly WGVgContractsBook Book = book;
}

/// <summary>Dispatch uses the same server actions as the PDA.</summary>
[Serializable, NetSerializable]
public sealed class WGVgDispatchMessage(CartridgeMessageEvent request) : EuiMessageBase
{
    public readonly CartridgeMessageEvent Request = request;
}
