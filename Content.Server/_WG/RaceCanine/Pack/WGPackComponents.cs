using Content.Shared.Alert;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceCanine.Pack;

/// <summary>A body that can take a few people into its pack, each of whom agrees first.</summary>
[RegisterComponent, Access(typeof(WGPackSystem))]
public sealed partial class WGPackComponent : Component
{
    [DataField]
    public int MaxMembers = 3;

    /// <summary>The alert that asks someone to join.</summary>
    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGPackAsk";

    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(20);

    /// <summary>The player who gathered this pack. Someone else in the same body has none of it.</summary>
    [ViewVariables]
    public NetUserId? Keeper;

    /// <summary>The players in the pack.</summary>
    [ViewVariables]
    public Dictionary<NetUserId, WGPackMember> Members = new();
}

/// <summary>The body a player was in when they agreed, and the name it went by.</summary>
public readonly record struct WGPackMember(EntityUid Body, string Name);

/// <summary>A body whose player is in one pack or more, and can leave each of them.</summary>
[RegisterComponent, Access(typeof(WGPackSystem))]
public sealed partial class WGPackmateComponent : Component
{
    /// <summary>Whose packs these are, with the name each went by at the time.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, string> Packs = new();
}
