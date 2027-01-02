using Content.Shared._WG.Shards;
using Robust.Shared.Map;

namespace Content.Server._WG.Shards.Gates;

/// <summary>A gate on the edge of a zone. It isn't saved: where it stands follows from the zone's numbers.</summary>
[RegisterComponent, Access(typeof(WGGateSystem))]
public sealed partial class WGGateComponent : Component
{
    /// <summary>Which of its zone's gates it is.</summary>
    [ViewVariables]
    public int Index;

    [ViewVariables]
    public WGGateSpot Spot;

    /// <summary>The one that is unlike the others.</summary>
    [DataField]
    public bool Marked;

    [ViewVariables]
    public WGGateState State;

    /// <summary>The colour it shines in when it leads off this server.</summary>
    [DataField]
    public Color AwayLight = Color.FromHex("#7FD4FF");

    /// <summary>The colour it has otherwise.</summary>
    [ViewVariables]
    public Color? Light;
}

/// <summary>On the map of a zone: what is behind its gates, for as long as the zone stays as it is.</summary>
[RegisterComponent, Access(typeof(WGGateSystem))]
public sealed partial class WGGatesComponent : Component
{
    /// <summary>A new number puts the gates elsewhere, with something new behind them.</summary>
    [DataField]
    public int Number;

    /// <summary>The zones behind the gates somebody has come near to, by gate.</summary>
    [DataField]
    public Dictionary<int, Guid> Behind = new();

    /// <summary>Tiles from the middle of the zone to its edge when it was made. The setting may have changed since.</summary>
    [DataField]
    public int Half;

    /// <summary>The number whose gates have had their ground cleared.</summary>
    [DataField]
    public int? Cleared;
}

/// <summary>Raised to ask where a gate leads somebody. Whoever answers does it for this one person and every time anew.</summary>
[ByRefEvent]
public record struct WGGateLeadsEvent(EntityUid Who, WGShard From, bool Marked)
{
    /// <summary>The zone it leads to. Left empty, an ordinary gate leads to what its table gives and a marked one nowhere.</summary>
    public WGShard? To;

    /// <summary>Where they come out. Left empty, it is the far side of the zone.</summary>
    public EntityCoordinates? Where;

    /// <summary>Which of its zone's gates it is.</summary>
    public int Index;

    public EntityUid Gate;

    /// <summary>Set if it leads this person off the server. Then <see cref="WGGateAwayEvent"/> is raised for as long as they stand in it.</summary>
    public bool Away;
}

/// <summary>Somebody stands in a gate that leads off this server.</summary>
[ByRefEvent]
public readonly record struct WGGateAwayEvent(EntityUid Who, EntityUid Gate, WGShard From, int Index);