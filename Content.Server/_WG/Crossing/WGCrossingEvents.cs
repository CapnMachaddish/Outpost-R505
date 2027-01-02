using Content.Shared._WG.Crossing;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.Crossing;

/// <summary>Asks where somebody comes out. Whoever has a place for them sets it. Until somebody does, it is asked again.</summary>
[ByRefEvent]
public record struct WGCrossingArrivalEvent(ICommonSession Player, string Planet, bool Home, EntityUid Body)
{
    /// <summary>Their body, still out of reach. Invalid while it is packed.</summary>
    public readonly EntityUid Body = Body;

    /// <summary>Whether they left from here and never got over.</summary>
    public readonly bool Home = Home;

    public EntityCoordinates? Where;
}

/// <summary>Somebody is about to be packed. What their body should know when it is unpacked is put on it now.</summary>
[ByRefEvent]
public readonly record struct WGCrossingLeavingEvent(EntityUid Body, MapCoordinates From);

/// <summary>Somebody is on their way to the other server. Their body is deleted right after this.</summary>
[ByRefEvent]
public readonly record struct WGCrossingLeftEvent(EntityUid Body, NetUserId User, string Planet, MapCoordinates From);

/// <summary>Somebody has come from the other server and is in their body.</summary>
[ByRefEvent]
public readonly record struct WGCrossingCameEvent(EntityUid Body, NetUserId User, string Planet, bool Home);
