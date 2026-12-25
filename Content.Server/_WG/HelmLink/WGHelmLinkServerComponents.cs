using Content.Shared._WG.ShipAccess;
using Robust.Shared.Network;

namespace Content.Server._WG.HelmLink;

/// <summary>A helm with someone's cable in it.</summary>
[RegisterComponent]
public sealed partial class WGLinkedHelmComponent : Component
{
    [ViewVariables]
    public EntityUid Pilot;

    /// <summary>Whether the helm got its own sight for the link, to be taken off again.</summary>
    [ViewVariables]
    public bool AddedVision;
}

/// <summary>Someone who has asked a ship's owner for leave to plug in.</summary>
[RegisterComponent]
public sealed partial class WGHelmAskComponent : Component
{
    [ViewVariables]
    public EntityUid Ship;
}

/// <summary>Which players a ship's owner has given leave to plug into its helm. Lasts for the round and isn't saved.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGShipLeaveComponent : Component
{
    [ViewVariables]
    public Dictionary<NetUserId, WGShipLeave> Given = new();
}

/// <summary>One owner's leave: who gave it, and the ship's owner keys then. It ends once neither is the ship's owner.</summary>
public readonly record struct WGShipLeave(NetUserId Giver, List<WGShipAccessKey> Keys);
