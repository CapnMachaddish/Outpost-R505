using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceTajaran;

/// <summary>Someone who makes a guest of whoever drinks caravan tea from their hand, and who can tell another's guest.</summary>
[RegisterComponent, Access(typeof(WGGuestTeaSystem))]
public sealed partial class WGTeaHostComponent : Component
{
    [DataField]
    public ProtoId<ReagentPrototype> Tea = "WGTeaCaravan";

    /// <summary>The wait between one new guest and the next.</summary>
    [DataField]
    public TimeSpan GuestEvery = TimeSpan.FromMinutes(5);

    /// <summary>How long a cup taken from the hand stays an invitation.</summary>
    [DataField]
    public TimeSpan CupStaysWarm = TimeSpan.FromMinutes(10);

    /// <summary>When this body can have the next guest. A player's wait is kept by player as well, for their other bodies.</summary>
    [ViewVariables]
    public TimeSpan NextGuest;
}

/// <summary>On someone who took a cup from a host's hand and hasn't drunk from it yet.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGGuestTeaSystem))]
public sealed partial class WGTeaInvitedComponent : Component
{
    [ViewVariables]
    public EntityUid Host;

    [ViewVariables]
    public EntityUid Cup;

    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>On a body that drank guest tea this round. Only a host sees it, and only on a face they can see.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGGuestTeaSystem))]
public sealed partial class WGTeaGuestComponent : Component
{
    /// <summary>The hosts, and the name each went by then, latest last.</summary>
    [ViewVariables]
    public List<(EntityUid Host, string Name)> Hosts = new();
}