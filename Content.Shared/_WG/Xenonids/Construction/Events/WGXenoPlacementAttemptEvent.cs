using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Xenonids.Construction.Events;

/// <summary>Checks server-side placement rules before a secretion starts and again before spending plasma.</summary>
[ByRefEvent]
public record struct WGXenoPlacementAttemptEvent(EntityPrototype Structure, EntityCoordinates Target, string? Failure = null);
