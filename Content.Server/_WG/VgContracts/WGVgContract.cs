using System.Linq;
using Content.Server._WG.Contracts;
using Content.Server.Administration;
using Content.Shared._WG.VgContracts;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Network;

namespace Content.Server._WG.VgContracts;

/// <summary>One contract between a client and the Viper Group, kept for the round.</summary>
public sealed class WGVgContract
{
    public int Id;
    public WGVgContractKind Kind;
    public WGVgContractStatus Status = WGVgContractStatus.Open;
    public WGVgCloseReason Closed;

    /// <summary>Its place among the round's closings, 0 while live.</summary>
    public int ClosedOrder;
    public WGVgPayMode PayMode;

    public WGContractHolder Client;

    /// <summary>The Viper who signed and is paid. Null while open.</summary>
    public WGContractHolder? Signer;
    public WGContractHolder? Assigned;

    /// <summary>The signer's rank and name as the contract shows them.</summary>
    public string SignerName = string.Empty;

    public string Title = string.Empty;
    public string Details = string.Empty;
    public List<WGVgTarget> Targets = new();

    /// <summary>The price for the whole contract. It cannot change once signed.</summary>
    public int Price;

    /// <summary>Money that has reached the Vipers, less anything a drop paid back.</summary>
    public int Paid;

    /// <summary>Money for finished work that could not be moved when it fell due.</summary>
    public int Due;
    public TimeSpan? DueSince;

    /// <summary>The Vipers' counter-offer while open, 0 for none.</summary>
    public int Quote;

    /// <summary>Incremented whenever the terms on the open offer change.</summary>
    public int Revision;
    public int Reserved;
    internal bool Saving;
    internal bool Dropping;

    /// <summary>How often its debt and its refund were tried since one of its parties moved to another server.</summary>
    internal (int Due, int Refund) MoveTries;
    internal int Queued;
    internal readonly Dictionary<WGContractHolder, (int Slot, bool Persistent)> Accounts = new();
    public TimeSpan SignedAt;
    public TimeSpan Expires;
    public List<WGContractHolder> Crew = new();

    public TimeSpan? JobDoneAt;

    public List<WGVgMessage> Thread = new();

    /// <summary>How many thread lines each side has read.</summary>
    public int ClientSeen;
    public int VipersSeen;

    /// <summary>Whether it is still on the books: open, in work, or owed.</summary>
    public bool Live => Status != WGVgContractStatus.Closed;

    /// <summary>The part of the price that moves at signing.</summary>
    public int Before => WGVgContractRules.Before(Price, PayMode);

    /// <summary>The part of the price that moves as the work is done.</summary>
    public int Rest => Price - Before;
}

/// <summary>One person or ship on a contract's list.</summary>
public sealed class WGVgTarget
{
    public string Name = string.Empty;
    public WGVgTargetState State;

    /// <summary>The character, for a cull or an extraction.</summary>
    public WGContractHolder? Person;

    /// <summary>The grid, for a hull contract.</summary>
    public EntityUid? Ship;

    /// <summary>The body a cull is on: the one its target was in at the signing. A body taken later is free of it.</summary>
    public EntityUid? Body;

    /// <summary>An extraction target has been seen away from Central since the signing.</summary>
    public bool Away;
    public bool Participated;

    /// <summary>The ship has had a powered helm since the signing, so losing it means something.</summary>
    public bool SeenActive;

    /// <summary>Since when the ship has lain undocked with no powered helm. Null while it has power or lies in dock.</summary>
    public TimeSpan? DarkSince;
}

/// <summary>One line in a contract's thread.</summary>
public sealed record WGVgMessage(NetUserId User, string Sender, bool FromVipers, string Text, TimeSpan At);

/// <summary>Marks the Viper Group's contract app.</summary>
[RegisterComponent]
public sealed partial class WGVgContractsCartridgeComponent : Component
{
    /// <summary>The contract whose page is open, 0 for none. Its thread is the only one sent.</summary>
    [ViewVariables]
    public int Open;
}

/// <summary>On the body a signed cull contract is on, so that body's death is heard.</summary>
[RegisterComponent]
public sealed partial class WGVgContractQuarryComponent : Component;

/// <summary>Tracks the instant an extraction target changes grids.</summary>
[RegisterComponent]
public sealed partial class WGVgExtractionComponent : Component;

/// <summary>On a ship a signed hull contract names, so its end is heard.</summary>
[RegisterComponent]
public sealed partial class WGVgContractHullComponent : Component;

/// <summary>On the body of a client who left a finished contract unpaid and was marked for it.</summary>
[RegisterComponent]
public sealed partial class WGVgBetrayerComponent : Component;

/// <summary>Lists every contract on the Viper Group's book this round, with its client, signer and money.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class VgContractListCommand : LocalizedEntityCommands
{
    [Dependency] private WGVgContractSystem _contracts = default!;

    public override string Command => "vgcontractlist";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var all = _contracts.All.OrderBy(c => c.Id).ToList();
        if (all.Count == 0)
        {
            shell.WriteLine(Loc.GetString("cmd-vgcontractlist-none"));
            return;
        }

        foreach (var contract in all)
        {
            shell.WriteLine(Loc.GetString("cmd-vgcontractlist-entry",
                ("id", contract.Id),
                ("kind", contract.Kind.ToString()),
                ("status", contract.Status.ToString()),
                ("client", contract.Client.Character),
                ("signer", contract.SignerName.Length > 0 ? contract.SignerName : "-"),
                ("price", contract.Price),
                ("paid", contract.Paid),
                ("due", contract.Due),
                ("what", contract.Targets.Count > 0 ? string.Join(", ", contract.Targets.Select(t => $"{t.Name} ({t.State})")) : contract.Title)));
        }
    }
}

/// <summary>Settle an unconfirmed report after reviewing the contract and its messages.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class VgContractResolveCommand : LocalizedEntityCommands
{
    [Dependency] private WGVgContractSystem _contracts = default!;

    public override string Command => "vgcontractresolve";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 2 || !int.TryParse(args[0], out var id) || args[1] is not ("approve" or "dismiss"))
        {
            shell.WriteError(Loc.GetString("cmd-vgcontractresolve-help"));
            return;
        }

        if (!_contracts.ResolveDispute(id, args[1] == "approve", shell.Player?.Name ?? "console"))
        {
            shell.WriteError(Loc.GetString("cmd-vgcontractresolve-invalid"));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-vgcontractresolve-success", ("id", id)));
    }
}
