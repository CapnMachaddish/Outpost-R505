using Content.Shared._WG.Contracts;
using Content.Shared._WG.PlanetWarrants;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PlanetWarrants;

/// <summary>On whatever a planetary warrant is for: its board entry, its bounty and the players who have hurt it.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGPlanetWarrantSystem))]
public sealed partial class WGPlanetWarrantTargetComponent : Component
{
    [ViewVariables]
    public ProtoId<WGPlanetWarrantTargetPrototype> Kind;

    /// <summary>The board entry; null when the board was not up, and the warrant still pays.</summary>
    [ViewVariables]
    public uint? Contract;

    /// <summary>The ground layer of the world it is wanted on.</summary>
    [ViewVariables]
    public EntityUid Ground;

    /// <summary>The world's name, as posted.</summary>
    [ViewVariables]
    public string World = string.Empty;

    /// <summary>The board entry's name.</summary>
    [ViewVariables]
    public string Name = string.Empty;

    [ViewVariables]
    public int Bounty;

    [ViewVariables]
    public ProtoId<WGContractorPrototype> Contractor;

    /// <summary>Standing each player paid gains with <see cref="Contractor"/>.</summary>
    [ViewVariables]
    public int Standing;

    /// <summary>Players who hurt it, or its crew, in person.</summary>
    [ViewVariables]
    public HashSet<NetUserId> Damagers = new();

    /// <summary>A wanted vehicle's crew; the warrant is taken once all of them are dead.</summary>
    [ViewVariables]
    public List<EntityUid> Crew = new();

    /// <summary>Paid or withdrawn; nothing more happens to it.</summary>
    [ViewVariables]
    public bool Closed;
}

/// <summary>A crewman of a wanted vehicle: hurting him counts toward the vehicle's warrant.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGPlanetWarrantSystem))]
public sealed partial class WGPlanetWarrantCrewmanComponent : Component
{
    [ViewVariables]
    public EntityUid Target;
}

/// <summary>On a world's ground layer: how many warrants it keeps posted, which are open and when it may post again.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGPlanetWarrantSystem))]
public sealed partial class WGPlanetWarrantWorldComponent : Component
{
    [ViewVariables]
    public int Cap;

    [ViewVariables]
    public TimeSpan NextPost;

    [ViewVariables]
    public List<EntityUid> Targets = new();

    /// <summary>When a repair of the world's comms mast may pay again.</summary>
    [ViewVariables]
    public TimeSpan NextRestorationPay;
}
