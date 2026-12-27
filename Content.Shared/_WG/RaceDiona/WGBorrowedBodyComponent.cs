using Content.Shared._NF.Cloning;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceDiona;

/// <summary>
/// A body played by someone else than the player whose character it is. Whatever belongs to that player and not to the body (money,
/// boxes, papers, messages, what is saved) is shut while it is here. A clone of the body has it too.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGBorrowedBodyComponent : Component, ITransferredByCloning
{
    /// <summary>The user ID of the player whose character this is. Only the server knows.</summary>
    [DataField]
    public string OwnerUser = string.Empty;

    /// <summary>Whether the body had a bank account to give back.</summary>
    [DataField]
    public bool HadBank;
}
