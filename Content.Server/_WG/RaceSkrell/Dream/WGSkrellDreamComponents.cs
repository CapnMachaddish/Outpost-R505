using System.Numerics;
using Content.Shared.Alert;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceSkrell.Dream;

/// <summary>A Skrell who can share its dreams, and the garden it has dreamed up so far this round.</summary>
[RegisterComponent, Access(typeof(WGSkrellDreamSystem))]
public sealed partial class WGSkrellDreamHostComponent : Component
{
    [DataField]
    public ProtoId<AlertPrototype> InviteAlert = "WGSharedDreamInvite";

    /// <summary>How long someone has to dream to wake rested, for how long, and how often.</summary>
    [DataField]
    public TimeSpan RestAfter = TimeSpan.FromMinutes(10);

    [DataField]
    public TimeSpan RestedFor = TimeSpan.FromMinutes(20);

    [DataField]
    public TimeSpan RestedEvery = TimeSpan.FromHours(1);

    /// <summary>What a guest can leave behind, one for each player who comes for the first time in a round.</summary>
    [DataField]
    public List<EntProtoId> Gifts = new();

    /// <summary>What guests have left so far, and where it stands.</summary>
    [ViewVariables]
    public List<(EntProtoId Proto, Vector2 At)> Garden = new();

    [ViewVariables]
    public HashSet<NetUserId> Came = new();

    /// <summary>The dream's map and ground while it is open.</summary>
    [ViewVariables]
    public EntityUid? Map;

    [ViewVariables]
    public EntityUid? Ground;

    /// <summary>Everyone asked so far.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Asked = new();
}

/// <summary>On a sleeper near an open dream: they can step into it.</summary>
[RegisterComponent, Access(typeof(WGSkrellDreamSystem))]
public sealed partial class WGSkrellDreamInvitedComponent : Component
{
    [ViewVariables]
    public EntityUid Host;
}

/// <summary>On the sleeping body of someone who is in a dream.</summary>
[RegisterComponent, Access(typeof(WGSkrellDreamSystem))]
public sealed partial class WGSkrellDreamerComponent : Component
{
    /// <summary>The Skrell whose dream it is. Their own body for the Skrell itself.</summary>
    [ViewVariables]
    public EntityUid Host;

    /// <summary>The figure they walk the dream in.</summary>
    [ViewVariables]
    public EntityUid Self;

    /// <summary>The light over their body that everyone awake can see.</summary>
    [ViewVariables]
    public EntityUid Motes;

    [ViewVariables]
    public TimeSpan Since;

    /// <summary>Where the body lay when its player left it.</summary>
    [ViewVariables]
    public EntityCoordinates Lies;
}

/// <summary>On the figure someone walks a dream in.</summary>
[RegisterComponent, Access(typeof(WGSkrellDreamSystem))]
public sealed partial class WGSkrellDreamSelfComponent : Component
{
    [ViewVariables]
    public EntityUid Body;
}

/// <summary>Someone who slept well in a shared dream: their stamina comes back faster for a while.</summary>
[RegisterComponent, Access(typeof(WGSkrellDreamSystem)), AutoGenerateComponentPause]
public sealed partial class WGSkrellRestedComponent : Component
{
    [DataField, AutoPausedField]
    public TimeSpan Until;

    /// <summary>When a dream can do this again.</summary>
    [DataField, AutoPausedField]
    public TimeSpan Again;

    /// <summary>How much faster.</summary>
    [DataField]
    public float Bonus = 0.15f;
}
