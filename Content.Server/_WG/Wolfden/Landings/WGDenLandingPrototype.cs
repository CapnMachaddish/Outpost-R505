using Content.Server._WG.Shards;
using Content.Shared._WG.Planets;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfden.Landings;

/// <summary>The piece of a planet where those come out who reach Wolfden from that planet on Wolfgate.</summary>
[Prototype("wgDenLanding")]
public sealed partial class WGDenLandingPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The name of the planet.</summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>The planet on Wolfgate.</summary>
    [DataField(required: true)]
    public ProtoId<WGPlanetSurfacePrototype> Planet;

    [DataField(required: true)]
    public ProtoId<WGShardKindPrototype> Kind;
}

/// <summary>On the map of a landing zone that somebody has come to.</summary>
[RegisterComponent, Access(typeof(WGDenLandingSystem))]
public sealed partial class WGDenLandingComponent : Component
{
    [DataField]
    public ProtoId<WGDenLandingPrototype> Landing;

    /// <summary>The tile where people come out.</summary>
    [DataField]
    public Vector2i Arrival;

    /// <summary>The arch that stands there, since the zone was loaded.</summary>
    [ViewVariables]
    public EntityUid? Arch;
}
