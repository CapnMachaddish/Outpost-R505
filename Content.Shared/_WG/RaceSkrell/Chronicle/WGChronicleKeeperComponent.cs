using Content.Shared._NF.Cloning;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceSkrell.Chronicle;

/// <summary>
/// Someone who keeps a chronicle: a book that comes back every round with what they wrote in it. Only their own client
/// knows which book is theirs.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGChronicleKeeperComponent : Component, ITransferredByCloning
{
    /// <summary>The saved character this body is, or 0 for one that was never saved. Only the server knows it.</summary>
    [DataField]
    public int ProfileId;

    /// <summary>Their book, as last given to them.</summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid? Book;

    /// <inheritdoc/>
    public override bool SendOnlyToOwner => true;
}
