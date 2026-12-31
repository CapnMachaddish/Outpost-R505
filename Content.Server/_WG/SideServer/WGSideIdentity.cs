using Content.Shared._WG.SideServer;
using Content.Shared.Preferences;

namespace Content.Server._WG.SideServer;

/// <summary>What a server is to the others on its database. Stored by number, and read by the SSymphony panel.</summary>
public enum WGSideRole
{
    Off = 0,
    Main = 1,
    Side = 2,
}

/// <summary>
/// Who this server is among those that share its database, as the database layer needs to know it. There is none on a
/// server that has its database to itself.
/// </summary>
/// <param name="serverId">Its row in the server table.</param>
/// <param name="instance">This run of it. A crashed run and the one after it are strangers to each other.</param>
/// <param name="lapse">Seconds its sign of life lasts.</param>
public sealed class WGSideIdentity(WGSideRole role, int serverId, Guid instance, int lapse)
{
    public readonly WGSideRole Role = role;
    public readonly int ServerId = serverId;
    public readonly Guid Instance = instance;
    public readonly int Lapse = lapse;

    private volatile int _purse;

    /// <summary>The money used this round. Only a side server has any but the bank.</summary>
    public WGPurse Purse
    {
        get => IsSide ? (WGPurse) _purse : WGPurse.Bank;
        set => _purse = (int) value;
    }

    /// <summary>What a new wallet holds.</summary>
    public int WalletStart = HumanoidCharacterProfile.DefaultBalance;

    /// <summary>A side server writes banks, its wallets and how characters look, and nothing else of value.</summary>
    public bool IsSide => Role == WGSideRole.Side;
}

/// <summary>
/// A save of an account that another server holds now, or that nobody holds: what it would write is out of date. Never
/// tried again.
/// </summary>
public sealed class WGLeaseLostException(string message) : InvalidOperationException(message);

/// <summary>A side server tried to write something of value that belongs to the main server.</summary>
public sealed class WGSideRefusedException(string message) : InvalidOperationException(message);
