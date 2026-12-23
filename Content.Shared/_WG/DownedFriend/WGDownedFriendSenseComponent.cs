using Content.Shared.Alert;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.DownedFriend;

/// <summary>Feels which way the nearest of a few chosen people lies when they are down close by. An alert's arrow points there.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedWGDownedFriendSystem))]
public sealed partial class WGDownedFriendSenseComponent : Component
{
    /// <summary>How far away a downed friend is felt, in tiles.</summary>
    [DataField]
    public float Range = 20f;

    /// <summary>The alert whose icon, drawn pointing down, is turned toward the friend.</summary>
    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGDownedFriend";

    /// <summary>The way to the friend in the world, rounded so that it never gives a spot.</summary>
    [AutoNetworkedField]
    public Angle Way;

    /// <summary>The bodies felt for, each only while the player who agreed to it is in it.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, NetUserId> Friends = new();

    /// <summary>The friend felt now.</summary>
    [ViewVariables]
    public EntityUid? Felt;

    public override bool SendOnlyToOwner => true;
}
